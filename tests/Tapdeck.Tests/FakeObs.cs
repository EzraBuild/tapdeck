using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Tapdeck.Core.Obs;

namespace Tapdeck.Tests;

/// <summary>A tiny obs-websocket v5 server that follows the published protocol, for tests.</summary>
internal sealed class FakeObs : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly string? _password;
    private readonly List<WebSocket> _clients = [];

    private FakeObs(WebApplication app, string? password, int port)
    {
        _app = app;
        _password = password;
        Port = port;
    }

    public int Port { get; }

    public string Url => $"ws://127.0.0.1:{Port}";

    public bool Streaming { get; set; }

    public bool Recording { get; set; }

    public string Scene { get; set; } = "Main";

    public List<string> Scenes { get; } = ["Main", "BRB", "Ending"];

    public Dictionary<string, bool> Muted { get; } = new() { ["Mic/Aux"] = false, ["Desktop Audio"] = false };

    public List<string> Requests { get; } = [];

    public static Task<FakeObs> StartAsync(string? password) => StartAtAsync(password, Ports.Free());

    /// <summary>Starts on a given port, or returns null if it is still taken.</summary>
    public static async Task<FakeObs?> TryStartAtAsync(int port)
    {
        try
        {
            return await StartAtAsync(null, port);
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static async Task<FakeObs> StartAtAsync(string? password, int port)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, port));
        var app = builder.Build();
        var obs = new FakeObs(app, password, port);
        app.UseWebSockets();
        app.Map("/", obs.HandleAsync);
        await app.StartAsync();
        return obs;
    }

    /// <summary>Simulates OBS quitting: ExitStarted, then the socket closes.</summary>
    public async Task QuitAsync()
    {
        await BroadcastAsync("ExitStarted", new JsonObject());
        foreach (var c in _clients.ToList())
        {
            await c.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
        }
    }

    public Task BroadcastAsync(string type, JsonObject data)
    {
        var message = new JsonObject { ["op"] = 5, ["d"] = new JsonObject { ["eventType"] = type, ["eventIntent"] = 1, ["eventData"] = data } };
        return Task.WhenAll(_clients.ToList().Select(c => SendAsync(c, message)));
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private async Task HandleAsync(HttpContext ctx)
    {
        if (!ctx.WebSockets.IsWebSocketRequest)
        {
            ctx.Response.StatusCode = 400;
            return;
        }

        using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
        const string salt = "lM1GncleQOaCu9lT1yeUZhFYnqhsLLP1G5lAGo3ixaI=";
        const string challenge = "+IxH4CnCiqpX1rM9scsNynZzbOe4KhDeYcTNS3PDaeY=";
        var hello = new JsonObject { ["obsStudioVersion"] = "31.0.0", ["obsWebSocketVersion"] = "5.5.2", ["rpcVersion"] = 1 };
        if (_password is not null)
        {
            hello["authentication"] = new JsonObject { ["challenge"] = challenge, ["salt"] = salt };
        }

        await SendAsync(ws, new JsonObject { ["op"] = 0, ["d"] = hello });
        var identify = await ReceiveAsync(ws);
        if (identify?["op"]?.GetValue<int>() != 1)
        {
            return;
        }

        if (_password is not null && identify["d"]?["authentication"]?.GetValue<string>() != ObsClient.Authenticate(_password, salt, challenge))
        {
            await ws.CloseOutputAsync((WebSocketCloseStatus)4009, "Authentication failed.", CancellationToken.None);
            return;
        }

        await SendAsync(ws, new JsonObject { ["op"] = 2, ["d"] = new JsonObject { ["negotiatedRpcVersion"] = 1 } });
        lock (_clients)
        {
            _clients.Add(ws);
        }

        try
        {
            while (ws.State == WebSocketState.Open)
            {
                var message = await ReceiveAsync(ws);
                if (message is null)
                {
                    return;
                }

                if (message["op"]?.GetValue<int>() == 6)
                {
                    await RespondAsync(ws, message["d"]!.AsObject());
                }
            }
        }
        finally
        {
            lock (_clients)
            {
                _clients.Remove(ws);
            }
        }
    }

    private async Task RespondAsync(WebSocket ws, JsonObject request)
    {
        var type = request["requestType"]!.GetValue<string>();
        var data = request["requestData"] as JsonObject;
        Requests.Add(type);
        JsonObject? response = null;
        var ok = true;
        var code = 100;
        switch (type)
        {
            case "GetStreamStatus":
                response = new JsonObject { ["outputActive"] = Streaming };
                break;
            case "GetRecordStatus":
                response = new JsonObject { ["outputActive"] = Recording, ["outputPaused"] = false };
                break;
            case "GetCurrentProgramScene":
                response = new JsonObject { ["sceneName"] = Scene };
                break;
            case "GetSceneList":
                response = new JsonObject { ["scenes"] = new JsonArray(Scenes.AsEnumerable().Reverse().Select(s => (JsonNode)new JsonObject { ["sceneName"] = s }).ToArray()) };
                break;
            case "GetInputList":
                response = new JsonObject { ["inputs"] = new JsonArray(Muted.Keys.Select(s => (JsonNode)new JsonObject { ["inputName"] = s }).ToArray()) };
                break;
            case "GetInputMute":
                var name = data!["inputName"]!.GetValue<string>();
                ok = Muted.ContainsKey(name);
                code = ok ? 100 : 600;
                response = ok ? new JsonObject { ["inputMuted"] = Muted[name] } : null;
                break;
            case "SetCurrentProgramScene":
                var scene = data!["sceneName"]!.GetValue<string>();
                ok = Scenes.Contains(scene);
                code = ok ? 100 : 600;
                if (ok)
                {
                    Scene = scene;
                    await BroadcastAsync("CurrentProgramSceneChanged", new JsonObject { ["sceneName"] = scene });
                }

                break;
            case "ToggleStream":
                Streaming = !Streaming;
                response = new JsonObject { ["outputActive"] = Streaming };
                await BroadcastAsync("StreamStateChanged", new JsonObject { ["outputActive"] = Streaming, ["outputState"] = "x" });
                break;
            case "StartStream":
                ok = !Streaming;
                code = ok ? 100 : 500;
                if (ok)
                {
                    Streaming = true;
                    await BroadcastAsync("StreamStateChanged", new JsonObject { ["outputActive"] = true, ["outputState"] = "x" });
                }

                break;
            case "ToggleRecord":
                Recording = !Recording;
                await BroadcastAsync("RecordStateChanged", new JsonObject { ["outputActive"] = Recording, ["outputState"] = "x" });
                break;
            case "ToggleInputMute":
                var input = data!["inputName"]!.GetValue<string>();
                ok = Muted.ContainsKey(input);
                code = ok ? 100 : 600;
                if (ok)
                {
                    Muted[input] = !Muted[input];
                    response = new JsonObject { ["inputMuted"] = Muted[input] };
                    await BroadcastAsync("InputMuteStateChanged", new JsonObject { ["inputName"] = input, ["inputMuted"] = Muted[input] });
                }

                break;
            default:
                ok = false;
                code = 204;
                break;
        }

        var d = new JsonObject
        {
            ["requestType"] = type,
            ["requestId"] = request["requestId"]!.GetValue<string>(),
            ["requestStatus"] = new JsonObject { ["result"] = ok, ["code"] = code },
        };
        if (response is not null)
        {
            d["responseData"] = response;
        }

        await SendAsync(ws, new JsonObject { ["op"] = 7, ["d"] = d });
    }

    private static Task SendAsync(WebSocket ws, JsonObject message) =>
        ws.State == WebSocketState.Open
            ? ws.SendAsync(Encoding.UTF8.GetBytes(message.ToJsonString()), WebSocketMessageType.Text, true, CancellationToken.None)
            : Task.CompletedTask;

    private static async Task<JsonObject?> ReceiveAsync(WebSocket ws)
    {
        var buffer = new byte[16 * 1024];
        try
        {
            var result = await ws.ReceiveAsync(buffer, CancellationToken.None);
            return result.MessageType == WebSocketMessageType.Close ? null : JsonNode.Parse(buffer.AsSpan(0, result.Count)) as JsonObject;
        }
        catch (WebSocketException)
        {
            return null;
        }
    }
}
