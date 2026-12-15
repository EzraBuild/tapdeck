using System.Globalization;
using Microsoft.Extensions.Logging;
using Tapdeck.App.Platform;
using Tapdeck.App.Shell;
using Tapdeck.Core.Actions;
using Tapdeck.Core.Network;
using Tapdeck.Core.Server;
using Tapdeck.Core.Storage;

namespace Tapdeck.App;

internal static class Program
{
    private const string InstanceName = "Local\\Tapdeck.Instance";
    private const string ShowEventName = "Local\\Tapdeck.Show";

    [STAThread]
    private static int Main(string[] args)
    {
        // Must run first: during install, update and uninstall Velopack calls the app with hook
        // arguments and exits from inside Run().
        Velopack.VelopackApp.Build()
            .SetArgs(args)
            .OnBeforeUninstallFastCallback(_ => StartWithWindows.Remove())
            .Run();

        var options = CommandLine.Parse(args);
        if (options.Version)
        {
            Console.WriteLine(typeof(Program).Assembly.GetName().Version?.ToString(3));
            return 0;
        }
        if (options.Diagnose)
        {
            return Diagnostics.Run();
        }

        if (options.Editor)
        {
            return EditorWindow.Run(options.Url ?? "", options.DataDir ?? DefaultDataDir());
        }

        using var instance = new Mutex(initiallyOwned: true, options.Headless ? InstanceName + ".Headless." + Environment.ProcessId : InstanceName, out var first);
        if (!first)
        {
            // Tapdeck is already running: ask it to show itself and leave.
            using var show = EventWaitHandle.OpenExisting(ShowEventName);
            show.Set();
            return 0;
        }

        var dataDir = options.DataDir ?? DefaultDataDir();
        Directory.CreateDirectory(dataDir);
        var fileLog = new FileLoggerProvider(Path.Combine(dataDir, "logs"));
        using var loggerFactory = LoggerFactory.Create(b =>
        {
            b.SetMinimumLevel(LogLevel.Information);
            b.AddProvider(fileLog);
            if (options.Headless)
            {
                b.AddSimpleConsole();
            }
        });
        var log = loggerFactory.CreateLogger("Tapdeck");

        var settings = new SettingsStore(dataDir);
        var deckPort = options.DeckPort ?? PortPicker.Pick(settings.Current.DeckPort);
        if (options.DeckPort is null && deckPort != settings.Current.DeckPort)
        {
            log.LogWarning("Port {Old} is taken; using {New} from now on", settings.Current.DeckPort, deckPort);
            settings.Update(s => s.DeckPort = deckPort);
        }

        var editorPort = PortPicker.Pick(deckPort + 10, avoid: [deckPort]);
        var wwwroot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        var serverOptions = new TapdeckServerOptions
        {
            DataDir = dataDir,
            DeckPort = deckPort,
            EditorPort = editorPort,
            DeckAssetsDir = Path.Combine(wwwroot, "deck"),
            EditorAssetsDir = Path.Combine(wwwroot, "editor"),
        };

        using var realAudio = options.Demo ? null : CreateAudio(log);
        IAudioControl audio = options.Demo ? new DemoAudio() : realAudio!;
        var obs = new Tapdeck.Core.Obs.ObsClient(loggerFactory.CreateLogger("Tapdeck.Obs"));
        serverOptions.Obs = obs;
        serverOptions.Secrets = new DpapiSecretStore();
        serverOptions.Audio = audio;
        var nowPlaying = options.Demo
            ? DemoNowPlaying.Create(serverOptions.ArtDir)
            : WindowsNowPlaying.StartAsync(serverOptions.ArtDir, loggerFactory.CreateLogger("Tapdeck.Media")).GetAwaiter().GetResult();
        serverOptions.NowPlaying = nowPlaying;
        var exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Tapdeck.exe");
        // Reading the firewall takes up to half a second, and the editor asks often: keep the answer for 10 s.
        (FirewallView View, DateTime At)? firewallCache = null;
        serverOptions.Editor = new EditorServices
        {
            Images = new WindowsImages(),
            FirewallCheck = () =>
            {
                if (firewallCache is { } cached && DateTime.UtcNow - cached.At < TimeSpan.FromSeconds(10))
                {
                    return cached.View;
                }

                var report = Firewall.Check(exe, deckPort);
                var view = new FirewallView(report.Verdict.ToString(), report.FirewallOn, report.ActiveProfiles.ToString(), report.Reason, report.Verdict == FirewallVerdict.Blocked);
                firewallCache = (view, DateTime.UtcNow);
                return view;
            },
            FirewallAllow = () =>
            {
                firewallCache = null;
                return Firewall.RequestAllowRule(exe, deckPort);
            },
        };
        using var engine = new ActionEngine(new WindowsInput(), audio, new WindowsLauncher(), new ScriptRunner(), obs);
        var server = new TapdeckServer(serverOptions, engine, loggerFactory);
        if (server.LoadOutcome is DeckLoadOutcome.RecoveredFromBackup or DeckLoadOutcome.CorruptNoBackup)
        {
            log.LogWarning("deck.json was unreadable ({Outcome}); the broken file is kept at {Path}", server.LoadOutcome, server.CorruptCopy);
        }

        try
        {
            server.StartAsync().GetAwaiter().GetResult();
        }
        catch (IOException ex)
        {
            log.LogError(ex, "Could not start the server");
            if (!options.Headless)
            {
                MessageBox.Show(
                    $"Tapdeck couldn't start its server on port {deckPort}.\n\n{ex.Message}\n\nClose other copies of Tapdeck and try again.",
                    "Tapdeck",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }

            return 1;
        }

        try
        {
            if (options.Headless)
            {
                return RunHeadless(server);
            }

            ApplicationConfiguration.Initialize();
            using var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            StartWithWindows.Apply(server.Settings.Current.StartWithWindows, Environment.ProcessPath);
            using var updater = new Updater(loggerFactory.CreateLogger("Tapdeck.Update"));
            using var tray = new TrayApp(server, log, dataDir, updater);
            var watcher = new Thread(() =>
            {
                while (show.WaitOne())
                {
                    tray.ShowFromSecondInstance();
                }
            })
            {
                IsBackground = true,
                Name = "Tapdeck show listener",
            };
            watcher.Start();
            if (server.LoadOutcome == DeckLoadOutcome.CreatedDefault && !options.Startup)
            {
                tray.ShowFirstRunHint();
            }

            // Phones blocked by the firewall is the most common setup failure: warn before the first scan.
            _ = Task.Run(() =>
            {
                var firewall = serverOptions.Editor.FirewallCheck?.Invoke();
                if (firewall is { Verdict: "Blocked" })
                {
                    tray.ShowFirewallWarning(firewall.Reason);
                }
            });

            Application.Run(tray);
            return 0;
        }
        finally
        {
            server.DisposeAsync().AsTask().GetAwaiter().GetResult();
            obs.DisposeAsync().AsTask().GetAwaiter().GetResult();
            (nowPlaying as IDisposable)?.Dispose();
        }
    }

    private static string DefaultDataDir() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tapdeck");

    /// <summary>Core Audio can fail on a PC with a broken audio stack; the rest of Tapdeck must still run.</summary>
    private static CoreAudio? CreateAudioOrNull(ILogger log)
    {
        try
        {
            return new CoreAudio(log);
        }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            log.LogError(ex, "Windows audio is not available; mute and volume keys will report it");
            return null;
        }
    }

    private static AudioOrNothing CreateAudio(ILogger log) => new(CreateAudioOrNull(log));

    /// <summary>Runs without a tray icon, for end-to-end tests. Prints the URLs and stops when stdin closes.</summary>
    private static int RunHeadless(TapdeckServer server)
    {
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"deck-port={server.Options.DeckPort}"));
        Console.WriteLine("editor-url=" + server.EditorUrl);
        Console.WriteLine("pairing-url=" + server.PairingUrl());
        Console.WriteLine("ready");
        Console.Out.Flush();
        while (Console.ReadLine() is { } line)
        {
            if (line == "pairing-url")
            {
                Console.WriteLine("pairing-url=" + server.PairingUrl());
                Console.Out.Flush();
            }
        }

        return 0;
    }
}

internal sealed record CommandLine(bool Diagnose, bool Headless, bool Demo, bool Editor, bool Version, bool Startup, string? Url, string? DataDir, int? DeckPort)
{
    public static CommandLine Parse(string[] args)
    {
        string? Value(string name)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        var port = Value("--deck-port");
        return new CommandLine(
            args.Contains("--diagnose"),
            args.Contains("--headless"),
            args.Contains("--demo"),
            args.Contains("--editor"),
            args.Contains("--version"),
            args.Contains("--startup"),
            Value("--url"),
            Value("--data-dir"),
            port is null ? null : int.Parse(port, CultureInfo.InvariantCulture));
    }
}

/// <summary>`Tapdeck.exe --diagnose`: prints what setup sees on this PC.</summary>
internal static class Diagnostics
{
    public static int Run()
    {
        var inv = CultureInfo.InvariantCulture;
        Console.WriteLine("Network candidates (first is used for the QR code):");
        foreach (var c in NetworkCandidates.Discover())
        {
            Console.WriteLine(string.Format(inv, "  {0,4}  {1,-15} {2,-8} gw={3,-15} virtual={4}  {5} ({6})",
                c.Score, c.Address, c.Kind, c.Gateway, c.LikelyVirtual, c.AdapterName, c.Description));
        }

        var exe = Environment.ProcessPath ?? "Tapdeck.exe";
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var fw = Firewall.Check(exe, Settings.DefaultDeckPort);
        Console.WriteLine(string.Format(inv, "Firewall: {0} on {1} (firewall on: {2}) in {3} ms. {4}",
            fw.Verdict, fw.ActiveProfiles, fw.FirewallOn, sw.ElapsedMilliseconds, fw.Reason));
        Console.WriteLine(string.Format(inv, "Tapdeck integrity: {0}", Elevation.Current));
        var fg = Elevation.GetForegroundTarget();
        Console.WriteLine(fg is null ? "Foreground: none" : string.Format(inv, "Foreground: {0} ({1}) blocked={2}", fg.ProcessName, fg.Integrity, fg.InputBlocked));
        try
        {
            using var audio = new CoreAudio(Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
            foreach (var (device, muted, volume) in audio.Describe())
            {
                Console.WriteLine(string.Format(inv, "Audio: {0,-10} muted={1,-5} volume={2}%", device, muted, volume));
            }
        }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            Console.WriteLine("Audio: not available (" + ex.Message + ")");
        }

        var art = Path.Combine(Path.GetTempPath(), "tapdeck-diagnose-art");
        var media = WindowsNowPlaying.StartAsync(art, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance).GetAwaiter().GetResult();
        var now = media.Current;
        Console.WriteLine(now is null
            ? "Now playing: nothing"
            : string.Format(inv, "Now playing: \"{0}\" by {1}, {2}, art={3}, app={4}", now.Title, now.Artist ?? "?", now.Playing ? "playing" : "paused", now.ArtFile ?? "none", now.App));
        (media as IDisposable)?.Dispose();
        try
        {
            Directory.Delete(art, recursive: true);
        }
        catch (IOException)
        {
            // Temp folder; Windows cleans it eventually.
        }

        return 0;
    }
}
