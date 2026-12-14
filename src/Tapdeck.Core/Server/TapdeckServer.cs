using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Tapdeck.Core.Actions;
using Tapdeck.Core.Model;
using Tapdeck.Core.Network;
using Tapdeck.Core.Obs;
using Tapdeck.Core.Pairing;
using Tapdeck.Core.Protocol;
using Tapdeck.Core.State;
using Tapdeck.Core.Storage;

namespace Tapdeck.Core.Server;

public sealed class TapdeckServerOptions
{
    /// <summary>Port phones connect to, on every network adapter.</summary>
    public int DeckPort { get; set; } = Settings.DefaultDeckPort;

    /// <summary>Port for the editor, on 127.0.0.1 only.</summary>
    public int EditorPort { get; set; } = Settings.DefaultDeckPort + 10;

    public IPAddress DeckBindAddress { get; set; } = IPAddress.Any;

    public required string DataDir { get; set; }

    /// <summary>Built phone deck (web/deck/dist). Null serves a short notice instead.</summary>
    public string? DeckAssetsDir { get; set; }

    /// <summary>Built editor (web/editor/dist).</summary>
    public string? EditorAssetsDir { get; set; }

    public string PcName { get; set; } = Environment.MachineName;

    /// <summary>The PC's mDNS name, used by phones to survive IP changes.</summary>
    public string LocalName => PcName.ToLowerInvariant() + ".local";

    /// <summary>Secret for the editor, passed to it on the command line. New every run.</summary>
    public string EditorToken { get; set; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

    public TimeSpan PhoneIdleTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Lists the network addresses; replaced in tests.</summary>
    public Func<IReadOnlyList<NetworkCandidate>> Networks { get; set; } = NetworkCandidates.Discover;

    /// <summary>The OBS connection, shared with the action engine. Null runs without OBS.</summary>
    public ObsClient? Obs { get; set; }

    /// <summary>Encrypts the OBS password at rest.</summary>
    public ISecretStore? Secrets { get; set; }

    /// <summary>System audio, for live mic and speaker keys. Null leaves those keys without live state.</summary>
    public IAudioControl? Audio { get; set; }

    /// <summary>What's playing, for now-playing and play/pause keys.</summary>
    public INowPlaying? NowPlaying { get; set; }

    /// <summary>Album art the now-playing provider saves, served to phones at /art/.</summary>
    public string ArtDir => Path.Combine(DataDir, "art");

    /// <summary>Uploaded and app icons, served at /img/.</summary>
    public string ImagesDir => Path.Combine(DataDir, "images");

    /// <summary>Image processing, firewall and version info for the editor.</summary>
    public EditorServices Editor { get; set; } = new();
}

/// <summary>
/// The PC side: one Kestrel server with two listeners. Phones use the deck port on the LAN;
/// the editor uses a loopback-only port with a per-run token.
/// </summary>
public sealed class TapdeckServer : IAsyncDisposable
{
    public const string EditorCookie = "tapdeck_editor";

    private readonly TapdeckServerOptions _options;
    private readonly DeckStore _deckStore;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger _log;
    private readonly object _gate = new();
    private readonly EditorEvents _editorEvents = new();
    private readonly IActionRunner _actions;
    private readonly WifiKeepAwake _keepAwake;
    private WebApplication? _app;
    private Deck _deck;

    public TapdeckServer(
        TapdeckServerOptions options,
        IActionRunner actions,
        ILoggerFactory? loggerFactory = null,
        TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        _actions = actions;
        _loggerFactory = loggerFactory ?? Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance;
        _log = _loggerFactory.CreateLogger("Tapdeck.Server");
        Directory.CreateDirectory(options.DataDir);
        Settings = new SettingsStore(options.DataDir);
        Pairing = new PairingService(options.DataDir, time);
        States = new KeyStateStore(time);
        _deckStore = new DeckStore(options.DataDir, time);
        var (deck, outcome, corruptCopy) = _deckStore.Load(DefaultDeck.Create);
        _deck = deck;
        LoadOutcome = outcome;
        CorruptCopy = corruptCopy;
        Phones = new PhoneHub(Pairing, actions, States, () => Deck, PcInfo, _loggerFactory.CreateLogger("Tapdeck.Phones"), options.PhoneIdleTimeout, time);
        _keepAwake = new WifiKeepAwake(
            () => Settings.Current.WifiKeepAwake && Phones.AnyVisible,
            () => SelectedNetwork() is { Kind: NetworkKind.WiFi, Gateway: { } gateway } ? gateway : null);
        Phones.PhonesChanged += (_, _) =>
        {
            _editorEvents.Publish("phones");
            _keepAwake.Update();
        };
        Settings.Changed += (_, _) => _keepAwake.Update();
        Pairing.DevicePaired += (_, _) => _editorEvents.Publish("devices");
        Pairing.DeviceRevoked += (_, _) => _editorEvents.Publish("devices");
        Pairing.CodeChanged += (_, _) => _editorEvents.Publish("pairing");
        States.Changed += (_, _) => _editorEvents.Publish("states");
        if (options.Audio is not null || options.NowPlaying is not null)
        {
            LiveKeys = new LiveKeyStates(options.Audio ?? new NoAudio(), options.NowPlaying ?? new NoNowPlaying(), States, () => Deck);
            LiveKeys.RefreshNow();
        }

        if (options.Obs is { } obs)
        {
            ObsKeys = new ObsKeyStates(obs, States, () => Deck);
            obs.StateChanged += (_, _) => _editorEvents.Publish("obs");
        }
    }

    public ObsKeyStates? ObsKeys { get; }

    public LiveKeyStates? LiveKeys { get; }

    /// <summary>True while the Wi-Fi keep-awake is sending (a deck is visible on a Wi-Fi network).</summary>
    public bool KeepingWifiAwake => _keepAwake.Running;

    /// <summary>Runs a key's action from the editor's "Test on this PC" button.</summary>
    public Task<ActionResult> TestKeyAsync(Key key, CancellationToken cancellationToken) => _actions.RunAsync(key, cancellationToken);

    public event EventHandler<Deck>? DeckUpdated;

    public TapdeckServerOptions Options => _options;

    public SettingsStore Settings { get; }

    public PairingService Pairing { get; }

    public KeyStateStore States { get; }

    public PhoneHub Phones { get; }

    public DeckLoadOutcome LoadOutcome { get; }

    public string? CorruptCopy { get; }

    public EditorEvents EditorEvents => _editorEvents;

    public int DeckBackups => _deckStore.Backups().Count;

    public Deck Deck
    {
        get
        {
            lock (_gate)
            {
                return _deck;
            }
        }
    }

    /// <summary>Validates, saves (with a backup) and pushes a new deck to every phone.</summary>
    public IReadOnlyList<string> UpdateDeck(Deck deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        var errors = DeckValidator.Validate(deck);
        if (errors.Count > 0)
        {
            return errors;
        }

        lock (_gate)
        {
            _deckStore.Save(deck);
            _deck = deck;
        }

        Phones.DeckChanged(deck);
        _editorEvents.Publish("deck");
        DeckUpdated?.Invoke(this, deck);
        _ = ApplyObsSettingsAsync(onlyIfUsageChanged: true);
        LiveKeys?.RefreshNow();
        return [];
    }

    /// <summary>The address in the QR code: the chosen adapter, else the best one.</summary>
    public NetworkCandidate? SelectedNetwork()
    {
        var candidates = _options.Networks();
        var chosen = Settings.Current.AdapterId;
        return candidates.FirstOrDefault(c => c.AdapterId == chosen) ?? (candidates.Count > 0 ? candidates[0] : null);
    }

    public string? PairingUrl()
    {
        var network = SelectedNetwork();
        return network is null ? null : $"http://{network.Address}:{_options.DeckPort}/#pair={Pairing.CurrentCode.Code}";
    }

    /// <summary>
    /// Connects to OBS when the deck has OBS keys (or the user set OBS up), with the saved address and
    /// password. Without OBS keys Tapdeck leaves OBS alone, so it never polls a port for nothing.
    /// </summary>
    public async Task ApplyObsSettingsAsync(bool onlyIfUsageChanged = false)
    {
        if (_options.Obs is not { } obs)
        {
            return;
        }

        var wanted = ObsKeyStates.UsesObs(Deck);
        var running = obs.State.Connection != ObsConnection.Off;
        if (onlyIfUsageChanged && wanted == running)
        {
            ObsKeys?.Refresh();
            return;
        }

        var settings = Settings.Current;
        var password = settings.ObsPasswordProtected is { } p ? _options.Secrets?.Unprotect(p) : null;
        await obs.ConfigureAsync(wanted ? settings.ObsUrl : null, password);
        ObsKeys?.Refresh();
    }

    public string EditorUrl => $"http://127.0.0.1:{_options.EditorPort}/editor/?t={_options.EditorToken}";

    public PcInfo PcInfo() => new(_options.PcName, _options.LocalName, _options.DeckPort);

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Limits.MaxRequestBodySize = 8 * 1024 * 1024;
            k.Listen(_options.DeckBindAddress, _options.DeckPort);
            k.Listen(IPAddress.Loopback, _options.EditorPort);
        });
        var app = builder.Build();
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });
        app.Use(GuardAsync);
        MapDeck(app);
        EditorApi.Map(app, this);
        await app.StartAsync(cancellationToken);
        _app = app;
        await ApplyObsSettingsAsync();
        _log.LogInformation("Listening for phones on {Bind}:{Port}, editor on 127.0.0.1:{EditorPort}", _options.DeckBindAddress, _options.DeckPort, _options.EditorPort);
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
            _app = null;
        }

        LiveKeys?.Dispose();
        _keepAwake.Dispose();
    }

    /// <summary>Which port a request came in on decides what it may reach.</summary>
    private Task GuardAsync(HttpContext ctx, RequestDelegate next)
    {
        var port = ctx.Connection.LocalPort;
        var path = ctx.Request.Path.Value ?? "/";
        var host = ctx.Request.Host.Value;
        if (port == _options.DeckPort)
        {
            if (!RequestGuards.IsAllowedDeckHost(host, _options.DeckPort, _options.LocalName))
            {
                return Reject(ctx, StatusCodes.Status400BadRequest);
            }

            return IsDeckPath(path) ? next(ctx) : Reject(ctx, StatusCodes.Status404NotFound);
        }

        if (port == _options.EditorPort)
        {
            if (!RequestGuards.IsAllowedEditorHost(host, _options.EditorPort))
            {
                return Reject(ctx, StatusCodes.Status400BadRequest);
            }

            if (path.StartsWith("/editor", StringComparison.Ordinal))
            {
                return EditorPageAsync(ctx, next);
            }

            if (path.StartsWith("/api/", StringComparison.Ordinal))
            {
                return HasEditorCookie(ctx) ? next(ctx) : Reject(ctx, StatusCodes.Status401Unauthorized);
            }

            // The editor previews keys with the same icons and album art the phone sees.
            if (path.StartsWith("/img/", StringComparison.Ordinal) || path.StartsWith("/art/", StringComparison.Ordinal))
            {
                return HasEditorCookie(ctx) ? next(ctx) : Reject(ctx, StatusCodes.Status401Unauthorized);
            }
        }

        return Reject(ctx, StatusCodes.Status404NotFound);
    }

    private Task EditorPageAsync(HttpContext ctx, RequestDelegate next)
    {
        var token = ctx.Request.Query["t"].ToString();
        if (token.Length > 0)
        {
            if (!CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(token), System.Text.Encoding.UTF8.GetBytes(_options.EditorToken)))
            {
                return Reject(ctx, StatusCodes.Status401Unauthorized);
            }

            ctx.Response.Cookies.Append(EditorCookie, _options.EditorToken, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Strict,
                Path = "/",
                IsEssential = true,
            });
            ctx.Response.Redirect("/editor/");
            return Task.CompletedTask;
        }

        return HasEditorCookie(ctx) ? next(ctx) : Reject(ctx, StatusCodes.Status401Unauthorized, "Open the editor from the Tapdeck tray icon.");
    }

    internal bool HasEditorCookie(HttpContext ctx)
    {
        var cookie = ctx.Request.Cookies[EditorCookie];
        return cookie is not null
            && CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(cookie), System.Text.Encoding.UTF8.GetBytes(_options.EditorToken));
    }

    private static bool IsDeckPath(string path) =>
        path is "/" or "/index.html" or "/ws" or "/api/ping" or "/manifest.webmanifest" or "/favicon.svg"
        || path.StartsWith("/assets/", StringComparison.Ordinal)
        || path.StartsWith("/icons/", StringComparison.Ordinal)
        || path.StartsWith("/img/", StringComparison.Ordinal)
        || path.StartsWith("/art/", StringComparison.Ordinal);

    private static Task Reject(HttpContext ctx, int status, string? text = null)
    {
        ctx.Response.StatusCode = status;
        return text is null ? Task.CompletedTask : ctx.Response.WriteAsync(text);
    }

    private void MapDeck(WebApplication app)
    {
        app.MapGet("/api/ping", (HttpContext ctx) =>
        {
            // Read cross-origin by the deck when it checks whether <pc>.local works on this phone.
            ctx.Response.Headers.AccessControlAllowOrigin = "*";
            ctx.Response.Headers.CacheControl = "no-store";
            return Results.Json(new PingResponse(true, _options.PcName), ServerJsonContext.Default.PingResponse);
        });

        app.Map("/ws", async (HttpContext ctx) =>
        {
            if (ctx.Connection.LocalPort != _options.DeckPort || !ctx.WebSockets.IsWebSocketRequest)
            {
                ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            if (!RequestGuards.IsSameOrigin(ctx.Request.Headers.Origin, ctx.Request.Host.Value))
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            using var socket = await ctx.WebSockets.AcceptWebSocketAsync();
            await Phones.HandleAsync(socket, ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown", ctx.RequestAborted);
        });

        if (_options.DeckAssetsDir is { } deckDir && Directory.Exists(deckDir))
        {
            var files = new PhysicalFileProvider(Path.GetFullPath(deckDir));
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = files,
                OnPrepareResponse = c => c.Context.Response.Headers.CacheControl =
                    c.Context.Request.Path.StartsWithSegments("/assets") ? "public, max-age=31536000, immutable" : "no-cache",
            });
            app.MapGet("/", async (HttpContext ctx) =>
            {
                ctx.Response.ContentType = "text/html; charset=utf-8";
                ctx.Response.Headers.CacheControl = "no-cache";
                await ctx.Response.SendFileAsync(files.GetFileInfo("index.html"));
            });
        }
        else
        {
            app.MapGet("/", () => Results.Content(
                "<!doctype html><meta name=viewport content='width=device-width'><title>Tapdeck</title><p>Tapdeck is running, but the deck files are missing. Reinstall Tapdeck.",
                "text/html"));
        }

        Directory.CreateDirectory(_options.ArtDir);
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(_options.ArtDir),
            RequestPath = "/art",
            OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable",
        });

        var images = _options.ImagesDir;
        Directory.CreateDirectory(images);
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(images),
            RequestPath = "/img",
            OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable",
        });

        if (_options.EditorAssetsDir is { } editorDir && Directory.Exists(editorDir))
        {
            var editorFiles = new PhysicalFileProvider(Path.GetFullPath(editorDir));
            app.UseStaticFiles(new StaticFileOptions { FileProvider = editorFiles, RequestPath = "/editor" });
            app.MapGet("/editor/", async (HttpContext ctx) =>
            {
                ctx.Response.ContentType = "text/html; charset=utf-8";
                ctx.Response.Headers.CacheControl = "no-cache";
                await ctx.Response.SendFileAsync(editorFiles.GetFileInfo("index.html"));
            });
        }
        else
        {
            app.MapGet("/editor/", () => Results.Content("<!doctype html><title>Tapdeck editor</title><p>The editor files are missing.", "text/html"));
        }
    }
}

internal sealed record PingResponse(bool Ok, string Name);
