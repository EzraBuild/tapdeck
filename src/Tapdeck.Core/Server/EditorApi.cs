using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using QRCoder;
using Tapdeck.Core.Model;
using Tapdeck.Core.Storage;
using Tapdeck.Core.Templates;

namespace Tapdeck.Core.Server;

/// <summary>Tells open editors that something changed, so they fetch the status again.</summary>
public sealed class EditorEvents
{
    private readonly List<Channel<string>> _subscribers = [];

    public Channel<string> Subscribe()
    {
        var channel = Channel.CreateBounded<string>(new BoundedChannelOptions(64) { FullMode = BoundedChannelFullMode.DropOldest });
        lock (_subscribers)
        {
            _subscribers.Add(channel);
        }

        return channel;
    }

    public void Unsubscribe(Channel<string> channel)
    {
        lock (_subscribers)
        {
            _subscribers.Remove(channel);
        }
    }

    public void Publish(string topic)
    {
        lock (_subscribers)
        {
            foreach (var s in _subscribers)
            {
                s.Writer.TryWrite(topic);
            }
        }
    }
}

/// <summary>The editor's HTTP API. Reachable only on 127.0.0.1 with the per-run editor cookie.</summary>
internal static class EditorApi
{
    public static void Map(WebApplication app, TapdeckServer server)
    {
        var api = app.MapGroup("/api").AddEndpointFilter(async (ctx, next) =>
        {
            var http = ctx.HttpContext;
            if (http.Connection.LocalPort != server.Options.EditorPort)
            {
                return Results.NotFound();
            }

            // SameSite=Strict already keeps other sites' requests cookie-less; this also refuses any cross-origin write.
            var origin = http.Request.Headers.Origin.ToString();
            if (!HttpMethods.IsGet(http.Request.Method) && origin.Length > 0 && !RequestGuards.IsSameOrigin(origin, http.Request.Host.Value))
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            return await next(ctx);
        });

        api.MapGet("/status", () => Results.Json(Status(server), ServerJsonContext.Default.StatusResponse));

        api.MapPost("/pairing/refresh", () =>
        {
            server.Pairing.NewCode();
            return Results.Json(Status(server), ServerJsonContext.Default.StatusResponse);
        });

        api.MapDelete("/devices/{id}", (string id) =>
            server.Pairing.Revoke(id) ? Results.NoContent() : Results.NotFound());

        api.MapPatch("/devices/{id}", async (string id, HttpRequest request) =>
        {
            var body = await JsonSerializer.DeserializeAsync(request.Body, ServerJsonContext.Default.RenameRequest);
            return body?.Name is { } name && server.Pairing.Rename(id, name) ? Results.NoContent() : Results.NotFound();
        });

        api.MapPost("/network", async (HttpRequest request) =>
        {
            var body = await JsonSerializer.DeserializeAsync(request.Body, ServerJsonContext.Default.NetworkRequest);
            if (body?.AdapterId is { } adapterId && server.Options.Networks().All(c => c.AdapterId != adapterId))
            {
                return Results.BadRequest();
            }

            server.Settings.Update(s => s.AdapterId = body?.AdapterId);
            server.EditorEvents.Publish("pairing");
            return Results.Json(Status(server), ServerJsonContext.Default.StatusResponse);
        });

        api.MapGet("/obs", () => Results.Json(ObsView(server), ServerJsonContext.Default.ObsView));

        api.MapPut("/obs", async (HttpRequest request) =>
        {
            var body = await JsonSerializer.DeserializeAsync(request.Body, ServerJsonContext.Default.ObsSettingsRequest);
            if (body?.Url is { } url && (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("ws" or "wss")))
            {
                return Results.Json(new ErrorsResponse(["The OBS address must look like ws://127.0.0.1:4455."]), ServerJsonContext.Default.ErrorsResponse, statusCode: 422);
            }

            if (body?.Password is not null && server.Options.Secrets is null)
            {
                return Results.Json(new ErrorsResponse(["Passwords can't be stored on this system."]), ServerJsonContext.Default.ErrorsResponse, statusCode: 422);
            }

            server.Settings.Update(s =>
            {
                if (body?.Url is { } u)
                {
                    s.ObsUrl = u;
                }

                if (body?.ClearPassword == true)
                {
                    s.ObsPasswordProtected = null;
                }
                else if (!string.IsNullOrEmpty(body?.Password))
                {
                    s.ObsPasswordProtected = server.Options.Secrets!.Protect(body.Password);
                }
            });
            await server.ApplyObsSettingsAsync();
            return Results.Json(ObsView(server), ServerJsonContext.Default.ObsView);
        });

        api.MapGet("/obs/scenes", async (CancellationToken ct) =>
            Results.Json(server.Options.Obs is { } obs ? await obs.SceneNamesAsync(ct) : [], ServerJsonContext.Default.IReadOnlyListString));

        api.MapGet("/obs/inputs", async (CancellationToken ct) =>
            Results.Json(server.Options.Obs is { } obs ? await obs.InputNamesAsync(ct) : [], ServerJsonContext.Default.IReadOnlyListString));

        api.MapPost("/keys/{id}/test", async (string id, CancellationToken ct) =>
        {
            var key = server.Deck.FindKey(id);
            if (key is null)
            {
                return Results.NotFound();
            }

            var result = await server.TestKeyAsync(key, ct);
            return Results.Json(new TestResponse(result.Ok, result.Error), ServerJsonContext.Default.TestResponse);
        });

        api.MapPost("/images", async (HttpRequest request) =>
        {
            if (server.Options.Editor.Images is not { } images)
            {
                return Errors("Pictures can't be processed on this system.", 501);
            }

            using var buffer = new MemoryStream();
            await request.Body.CopyToAsync(buffer);
            if (buffer.Length == 0 || buffer.Length > 8 * 1024 * 1024)
            {
                return Errors("Pick a picture smaller than 8 MB.", 413);
            }

            var (png, error) = images.Normalize(buffer.ToArray());
            return png is null ? Errors(error ?? "That picture can't be used.", 422) : SaveIcon(server, png);
        });

        api.MapPost("/images/from-app", async (HttpRequest request) =>
        {
            var body = await JsonSerializer.DeserializeAsync(request.Body, ServerJsonContext.Default.FromAppRequest);
            if (server.Options.Editor.Images is not { } images || string.IsNullOrWhiteSpace(body?.Path))
            {
                return Errors("No app to take the icon from.", 422);
            }

            var (png, error) = images.FromApp(body.Path);
            return png is null ? Errors(error ?? "That app has no icon.", 422) : SaveIcon(server, png);
        });

        api.MapPost("/firewall/allow", () =>
        {
            if (server.Options.Editor.FirewallAllow is not { } allow)
            {
                return Errors("Tapdeck can't change the firewall on this system.", 501);
            }

            return allow()
                ? Results.Json(Status(server), ServerJsonContext.Default.StatusResponse)
                : Errors("Windows didn't add the rule. If you clicked No, try again and click Yes.", 409);
        });

        api.MapGet("/settings", () => Results.Json(SettingsView(server), ServerJsonContext.Default.SettingsView));

        api.MapPatch("/settings", async (HttpRequest request) =>
        {
            var body = await JsonSerializer.DeserializeAsync(request.Body, ServerJsonContext.Default.SettingsPatch);
            server.Settings.Update(s =>
            {
                if (body?.WifiKeepAwake is { } keepAwake)
                {
                    s.WifiKeepAwake = keepAwake;
                }

                if (body?.StartWithWindows is { } start)
                {
                    s.StartWithWindows = start;
                }
            });
            return Results.Json(SettingsView(server), ServerJsonContext.Default.SettingsView);
        });

        api.MapGet("/templates", () => Results.Json(
            TemplateCatalog.All.Select(t => new TemplateView(t.Id, t.Name, t.Description, t.SetupNote, Protocol.PhoneView.From(new Deck { Columns = 3, Rows = 4, Pages = [.. t.Pages] }).Pages)).ToList(),
            ServerJsonContext.Default.ListTemplateView));

        api.MapPost("/templates/{id}/apply", async (string id, HttpRequest request) =>
        {
            var template = TemplateCatalog.Find(id);
            if (template is null)
            {
                return Results.NotFound();
            }

            var body = await JsonSerializer.DeserializeAsync(request.Body, ServerJsonContext.Default.ApplyTemplateRequest);
            var result = TemplateApplier.Apply(server.Deck, template, body?.Replace == true);
            if (result.Deck is null)
            {
                return Errors(result.Error ?? "The template couldn't be added.", 422);
            }

            var errors = server.UpdateDeck(result.Deck);
            return errors.Count > 0
                ? Results.Json(new ErrorsResponse(errors), ServerJsonContext.Default.ErrorsResponse, statusCode: 422)
                : Results.Json(new ApplyTemplateResponse(result.FirstPageId, template.SetupNote), ServerJsonContext.Default.ApplyTemplateResponse);
        });

        api.MapGet("/deck", () => Results.Text(DeckStore.Serialize(server.Deck), "application/json"));

        api.MapPut("/deck", async (HttpRequest request) =>
        {
            Deck? deck;
            try
            {
                using var reader = new StreamReader(request.Body, Encoding.UTF8);
                deck = DeckStore.Deserialize(await reader.ReadToEndAsync());
            }
            catch (JsonException ex)
            {
                return Results.Json(new ErrorsResponse([$"The deck could not be read: {ex.Message}"]), ServerJsonContext.Default.ErrorsResponse, statusCode: 400);
            }

            if (deck is null)
            {
                return Results.Json(new ErrorsResponse(["The deck is empty."]), ServerJsonContext.Default.ErrorsResponse, statusCode: 400);
            }

            var errors = server.UpdateDeck(deck);
            return errors.Count == 0
                ? Results.Json(new ErrorsResponse([]), ServerJsonContext.Default.ErrorsResponse)
                : Results.Json(new ErrorsResponse(errors), ServerJsonContext.Default.ErrorsResponse, statusCode: 422);
        });

        api.MapGet("/events", async (HttpContext ctx) =>
        {
            if (!ctx.WebSockets.IsWebSocketRequest || !RequestGuards.IsSameOrigin(ctx.Request.Headers.Origin, ctx.Request.Host.Value))
            {
                ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            using var socket = await ctx.WebSockets.AcceptWebSocketAsync();
            var channel = server.EditorEvents.Subscribe();
            try
            {
                var receive = DrainAsync(socket, ctx.RequestAborted);
                await foreach (var topic in channel.Reader.ReadAllAsync(ctx.RequestAborted))
                {
                    if (socket.State != WebSocketState.Open || receive.IsCompleted)
                    {
                        break;
                    }

                    var json = JsonSerializer.Serialize(new ChangedEvent("changed", topic), ServerJsonContext.Default.ChangedEvent);
                    await socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, ctx.RequestAborted);
                }
            }
            catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
            {
                // The editor closed.
            }
            finally
            {
                server.EditorEvents.Unsubscribe(channel);
            }
        });
    }

    private static IResult Errors(string message, int status) =>
        Results.Json(new ErrorsResponse([message]), ServerJsonContext.Default.ErrorsResponse, statusCode: status);

    /// <summary>Stores an icon under its content hash: the same picture uploaded twice is stored once.</summary>
    private static IResult SaveIcon(TapdeckServer server, byte[] png)
    {
        var name = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png))[..32].ToLowerInvariant() + ".png";
        Directory.CreateDirectory(server.Options.ImagesDir);
        var path = Path.Combine(server.Options.ImagesDir, name);
        if (!File.Exists(path))
        {
            File.WriteAllBytes(path, png);
        }

        return Results.Json(new IconResponse("image:" + name), ServerJsonContext.Default.IconResponse);
    }

    internal static SettingsView SettingsView(TapdeckServer server)
    {
        var s = server.Settings.Current;
        return new SettingsView(s.WifiKeepAwake, s.StartWithWindows, server.Options.DeckPort, server.Options.DataDir, server.DeckBackups, server.Options.Editor.Version);
    }

    internal static ObsView ObsView(TapdeckServer server)
    {
        var settings = server.Settings.Current;
        var state = server.Options.Obs?.State ?? Tapdeck.Core.Obs.ObsState.Disconnected;
        return new ObsView(
            server.Options.Obs is not null,
            settings.ObsUrl,
            settings.ObsPasswordProtected is not null,
            state.Connection.ToString(),
            state.Problem,
            state.Streaming,
            state.Recording,
            state.CurrentScene,
            Tapdeck.Core.Obs.ObsKeyStates.UsesObs(server.Deck));
    }

    internal static StatusResponse Status(TapdeckServer server)
    {
        var code = server.Pairing.CurrentCode;
        var url = server.PairingUrl();
        var selected = server.SelectedNetwork();
        var connected = server.Phones.Phones;
        return new StatusResponse(
            new PcView(server.Options.PcName, server.Options.LocalName, server.Options.DeckPort),
            new PairingView(url, code.ExpiresAt, url is null ? [] : QrRows(url)),
            server.Pairing.Devices.Select(d => new DeviceView(
                d.Id,
                d.Name,
                d.PairedAt,
                d.LastSeenAt,
                d.LastAddress,
                connected.Any(p => p.DeviceId == d.Id),
                connected.Any(p => p.DeviceId == d.Id && p.Visible))).ToList(),
            server.Options.Networks().Select(c => new NetworkView(c.AdapterId, c.AdapterName, c.Kind.ToString(), c.Address.ToString(), c.LikelyVirtual, c.AdapterId == selected?.AdapterId)).ToList(),
            server.LoadOutcome.ToString(),
            server.CorruptCopy,
            server.Options.Editor.FirewallCheck?.Invoke(),
            server.Options.Editor.Version);
    }

    /// <summary>The QR code as rows of 0 and 1, so the editor can draw it in its own style.</summary>
    internal static IReadOnlyList<string> QrRows(string text)
    {
        using var data = QRCodeGenerator.GenerateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return data.ModuleMatrix.Select(row =>
        {
            var sb = new StringBuilder(row.Length);
            for (var i = 0; i < row.Length; i++)
            {
                sb.Append(row[i] ? '1' : '0');
            }

            return sb.ToString();
        }).ToList();
    }

    private static async Task DrainAsync(WebSocket socket, CancellationToken ct)
    {
        var buffer = new byte[256];
        while (socket.State == WebSocketState.Open)
        {
            var result = await socket.ReceiveAsync(buffer, ct);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return;
            }
        }
    }
}

internal sealed record StatusResponse(
    PcView Pc,
    PairingView Pairing,
    IReadOnlyList<DeviceView> Devices,
    IReadOnlyList<NetworkView> Networks,
    string DeckLoad,
    string? CorruptCopy,
    FirewallView? Firewall,
    string Version);

internal sealed record PcView(string Name, string LocalName, int Port);

internal sealed record PairingView(string? Url, DateTimeOffset ExpiresAt, IReadOnlyList<string> Qr);

internal sealed record DeviceView(string Id, string Name, DateTimeOffset PairedAt, DateTimeOffset? LastSeenAt, string? LastAddress, bool Connected, bool Visible);

internal sealed record NetworkView(string AdapterId, string Name, string Kind, string Address, bool LikelyVirtual, bool Selected);

internal sealed record ObsView(bool Available, string Url, bool HasPassword, string Connection, string? Problem, bool Streaming, bool Recording, string? CurrentScene, bool UsedByDeck);

internal sealed record ObsSettingsRequest(string? Url, string? Password, bool? ClearPassword);

internal sealed record TestResponse(bool Ok, string? Error);

internal sealed record TemplateView(string Id, string Name, string Description, string? SetupNote, IReadOnlyList<Protocol.PhonePage> Pages);

internal sealed record ApplyTemplateRequest(bool? Replace);

internal sealed record ApplyTemplateResponse(string? PageId, string? SetupNote);

internal sealed record IconResponse(string Icon);

internal sealed record FromAppRequest(string? Path);

internal sealed record SettingsView(bool WifiKeepAwake, bool StartWithWindows, int DeckPort, string DataDir, int Backups, string Version);

internal sealed record SettingsPatch(bool? WifiKeepAwake, bool? StartWithWindows);

internal sealed record RenameRequest(string? Name);

internal sealed record NetworkRequest(string? AdapterId);

internal sealed record ErrorsResponse(IReadOnlyList<string> Errors);

internal sealed record ChangedEvent(string T, string Topic);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(StatusResponse))]
[JsonSerializable(typeof(RenameRequest))]
[JsonSerializable(typeof(NetworkRequest))]
[JsonSerializable(typeof(ErrorsResponse))]
[JsonSerializable(typeof(ChangedEvent))]
[JsonSerializable(typeof(PingResponse))]
[JsonSerializable(typeof(ObsView))]
[JsonSerializable(typeof(ObsSettingsRequest))]
[JsonSerializable(typeof(IReadOnlyList<string>))]
[JsonSerializable(typeof(TestResponse))]
[JsonSerializable(typeof(List<TemplateView>))]
[JsonSerializable(typeof(ApplyTemplateRequest))]
[JsonSerializable(typeof(ApplyTemplateResponse))]
[JsonSerializable(typeof(IconResponse))]
[JsonSerializable(typeof(FromAppRequest))]
[JsonSerializable(typeof(SettingsView))]
[JsonSerializable(typeof(SettingsPatch))]
[JsonSerializable(typeof(FirewallView))]
internal sealed partial class ServerJsonContext : JsonSerializerContext;
