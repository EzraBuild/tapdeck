using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Tapdeck.Core.Actions;
using Tapdeck.Core.Model;

namespace Tapdeck.Core.Obs;

public enum ObsConnection
{
    /// <summary>No OBS address set.</summary>
    Off,

    Connecting,

    Connected,

    /// <summary>Nothing answers at the address: OBS is closed, or its WebSocket server is off.</summary>
    NotRunning,

    /// <summary>OBS refused the password. Retrying won't help until the password changes.</summary>
    WrongPassword,

    /// <summary>OBS wants a password and none is set.</summary>
    NeedsPassword,
}

/// <summary>What OBS is doing right now, kept current from OBS events.</summary>
public sealed record ObsState(
    ObsConnection Connection,
    bool Streaming,
    bool Recording,
    string? CurrentScene,
    IReadOnlyDictionary<string, bool> InputMuted)
{
    public static readonly ObsState Disconnected = new(ObsConnection.Off, false, false, null, new Dictionary<string, bool>());

    /// <summary>A sentence for a greyed-out OBS key.</summary>
    public string? Problem => Connection switch
    {
        ObsConnection.Connected => null,
        ObsConnection.Off => "OBS isn't set up. Add it in Tapdeck on the PC.",
        ObsConnection.Connecting => "Connecting to OBS…",
        ObsConnection.WrongPassword => "OBS rejected the password. Check it in Tapdeck on the PC.",
        ObsConnection.NeedsPassword => "OBS needs its WebSocket password. Add it in Tapdeck on the PC.",
        _ => "OBS isn't running, or its WebSocket server is off (Tools > WebSocket Server Settings).",
    };
}

/// <summary>
/// obs-websocket v5 client (rpcVersion 1): authenticates, keeps the connection alive, tracks stream,
/// record, scene and input mute state, and runs OBS key actions.
/// </summary>
public sealed class ObsClient : IObsControl, IAsyncDisposable
{
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan[] Backoff = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)];

    /// <summary>General | Scenes | Inputs | Outputs. No high-volume events.</summary>
    private const int EventSubscriptions = (1 << 0) | (1 << 2) | (1 << 3) | (1 << 6);

    private readonly ILogger _log;
    private readonly object _gate = new();
    private readonly ConcurrentDictionary<string, (TaskCompletionSource<JsonObject> Done, Action<JsonObject>? Apply)> _pending = new(StringComparer.Ordinal);
    private CancellationTokenSource? _run;
    private Task? _loop;
    private ClientWebSocket? _socket;
    private ObsState _state = ObsState.Disconnected;
    private Func<IReadOnlyCollection<string>> _watchedInputs = () => [];
    private readonly SemaphoreSlim _sendGate = new(1, 1);

    public ObsClient(ILogger log)
    {
        _log = log;
    }

    /// <summary>Raised on any change of connection or OBS state.</summary>
    public event EventHandler<ObsState>? StateChanged;

    public ObsState State
    {
        get
        {
            lock (_gate)
            {
                return _state;
            }
        }
    }

    /// <summary>Inputs whose mute state keys show, read again on every connect.</summary>
    public void WatchInputs(Func<IReadOnlyCollection<string>> inputs) => _watchedInputs = inputs;

    /// <summary>Connects (and keeps reconnecting) to the given address. A null URL turns OBS off.</summary>
    public async Task ConfigureAsync(string? url, string? password)
    {
        await StopLoopAsync();
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("ws" or "wss"))
        {
            SetState(ObsState.Disconnected);
            return;
        }

        var run = new CancellationTokenSource();
        _run = run;
        _loop = Task.Run(() => LoopAsync(uri, password, run.Token));
    }

    public async ValueTask DisposeAsync()
    {
        await StopLoopAsync();
        _sendGate.Dispose();
    }

    public async Task<ActionResult> RunAsync(ActionSpec action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        var state = State;
        if (state.Connection != ObsConnection.Connected)
        {
            return ActionResult.Fail(state.Problem!);
        }

        var mode = action.Mode ?? "toggle";
        switch (action.Op)
        {
            case "scene" when !string.IsNullOrWhiteSpace(action.Scene):
                return await RequestAsync("SetCurrentProgramScene", new JsonObject { ["sceneName"] = action.Scene }, action.Scene, cancellationToken);

            case "stream":
                return await RequestAsync(mode switch { "start" => "StartStream", "stop" => "StopStream", _ => "ToggleStream" }, null, null, cancellationToken);

            case "record":
                return await RequestAsync(mode switch { "start" => "StartRecord", "stop" => "StopRecord", _ => "ToggleRecord" }, null, null, cancellationToken);

            case "mute" when !string.IsNullOrWhiteSpace(action.Source):
                return mode == "toggle"
                    ? await RequestAsync("ToggleInputMute", new JsonObject { ["inputName"] = action.Source }, action.Source, cancellationToken)
                    : await RequestAsync("SetInputMute", new JsonObject { ["inputName"] = action.Source, ["inputMuted"] = mode == "start" }, action.Source, cancellationToken);

            case "scene":
                return ActionResult.Fail("Choose the OBS scene for this key.");

            case "mute":
                return ActionResult.Fail("Choose the OBS audio source for this key.");

            default:
                return ActionResult.Fail($"Unknown OBS action \"{action.Op}\".");
        }
    }

    /// <summary>Scene names, for the editor's picker. Empty when OBS isn't connected.</summary>
    public async Task<IReadOnlyList<string>> SceneNamesAsync(CancellationToken cancellationToken)
    {
        if (State.Connection != ObsConnection.Connected)
        {
            return [];
        }

        var response = await SendRequestAsync("GetSceneList", null, cancellationToken);
        return response?["responseData"]?["scenes"]?.AsArray().Select(s => s?["sceneName"]?.GetValue<string>()).OfType<string>().Reverse().ToList() ?? [];
    }

    /// <summary>Audio-capable input names, for the editor's picker.</summary>
    public async Task<IReadOnlyList<string>> InputNamesAsync(CancellationToken cancellationToken)
    {
        if (State.Connection != ObsConnection.Connected)
        {
            return [];
        }

        var response = await SendRequestAsync("GetInputList", null, cancellationToken);
        return response?["responseData"]?["inputs"]?.AsArray().Select(s => s?["inputName"]?.GetValue<string>()).OfType<string>().ToList() ?? [];
    }

    /// <summary>The authentication string from obs-websocket's protocol: base64(sha256(base64(sha256(password + salt)) + challenge)).</summary>
    public static string Authenticate(string password, string salt, string challenge)
    {
        var secret = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(password + salt)));
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret + challenge)));
    }

    internal static string Describe(string requestType, JsonObject? status, string? subject)
    {
        var code = status?["code"]?.GetValue<int>() ?? 0;
        var comment = status?["comment"]?.GetValue<string>();
        return code switch
        {
            600 => $"OBS has no scene or source named \"{subject}\".",
            500 => requestType.Contains("Stream", StringComparison.Ordinal) ? "OBS is already streaming." : "OBS is already recording.",
            501 => requestType.Contains("Stream", StringComparison.Ordinal) ? "OBS isn't streaming." : "OBS isn't recording.",
            207 => "OBS is still starting up. Try again in a moment.",
            _ => comment is null ? $"OBS said no ({code})." : $"OBS: {comment}",
        };
    }

    private async Task<ActionResult> RequestAsync(string type, JsonObject? data, string? subject, CancellationToken ct)
    {
        JsonObject? response;
        try
        {
            response = await SendRequestAsync(type, data, ct);
        }
        catch (TimeoutException)
        {
            return ActionResult.Fail("OBS didn't answer in time.");
        }

        if (response is null)
        {
            return ActionResult.Fail(State.Problem ?? "Lost the connection to OBS.");
        }

        var status = response["requestStatus"]?.AsObject();
        return status?["result"]?.GetValue<bool>() == true
            ? ActionResult.Success
            : ActionResult.Fail(Describe(type, status, subject));
    }

    private async Task<JsonObject?> SendRequestAsync(string type, JsonObject? data, CancellationToken ct, Action<JsonObject>? apply = null)
    {
        var socket = _socket;
        if (socket is null || socket.State != WebSocketState.Open)
        {
            return null;
        }

        var id = Guid.NewGuid().ToString("N");
        var tcs = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = (tcs, apply);
        try
        {
            var d = new JsonObject { ["requestType"] = type, ["requestId"] = id };
            if (data is not null)
            {
                d["requestData"] = data;
            }

            await SendAsync(socket, 6, d, ct);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(RequestTimeout);
            try
            {
                return await tcs.Task.WaitAsync(timeout.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new TimeoutException($"OBS didn't answer {type}.");
            }
        }
        catch (WebSocketException)
        {
            return null;
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    private async Task LoopAsync(Uri uri, string? password, CancellationToken ct)
    {
        var attempt = 0;
        while (!ct.IsCancellationRequested)
        {
            SetState(State with { Connection = ObsConnection.Connecting });
            var outcome = await SessionAsync(uri, password, ct);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            if (outcome is ObsConnection.WrongPassword or ObsConnection.NeedsPassword)
            {
                SetState(ObsState.Disconnected with { Connection = outcome });
                return; // Waits for new settings.
            }

            SetState(ObsState.Disconnected with { Connection = ObsConnection.NotRunning });
            var delay = Backoff[Math.Min(attempt++, Backoff.Length - 1)];
            if (outcome == ObsConnection.Connected)
            {
                attempt = 0; // Was connected: OBS probably closed. Start the backoff again.
                delay = Backoff[0];
            }

            try
            {
                await Task.Delay(delay, ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>One connection, from connect to close. Returns how it ended.</summary>
    private async Task<ObsConnection> SessionAsync(Uri uri, string? password, CancellationToken ct)
    {
        using var socket = new ClientWebSocket();
        socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(15);
        try
        {
            using var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            connectTimeout.CancelAfter(TimeSpan.FromSeconds(5));
            await socket.ConnectAsync(uri, connectTimeout.Token);
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or HttpRequestException)
        {
            return ObsConnection.NotRunning;
        }

        var connected = false;
        try
        {
            var hello = await ReceiveAsync(socket, ct);
            if (hello?["op"]?.GetValue<int>() != 0)
            {
                return ObsConnection.NotRunning;
            }

            var identify = new JsonObject { ["rpcVersion"] = 1, ["eventSubscriptions"] = EventSubscriptions };
            if (hello["d"]?["authentication"] is JsonObject auth)
            {
                if (string.IsNullOrEmpty(password))
                {
                    return ObsConnection.NeedsPassword;
                }

                identify["authentication"] = Authenticate(password, auth["salt"]!.GetValue<string>(), auth["challenge"]!.GetValue<string>());
            }

            await SendAsync(socket, 1, identify, ct);
            var identified = await ReceiveAsync(socket, ct);
            if (identified is null)
            {
                return socket.CloseStatus is (WebSocketCloseStatus)4009 ? ObsConnection.WrongPassword : ObsConnection.NotRunning;
            }

            if (identified["op"]?.GetValue<int>() != 2)
            {
                return ObsConnection.NotRunning;
            }

            _socket = socket;
            connected = true;
            var refresh = RefreshAsync(ct);
            SetState(State with { Connection = ObsConnection.Connected });
            await ReadLoopAsync(socket, refresh, ct);
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or JsonException or InvalidOperationException or KeyNotFoundException)
        {
            _log.LogDebug("OBS connection ended: {Message}", ex.Message);
        }
        finally
        {
            _socket = null;
            foreach (var pending in _pending.Values)
            {
                pending.Done.TrySetCanceled(CancellationToken.None);
            }
        }

        return connected ? ObsConnection.Connected : (socket.CloseStatus is (WebSocketCloseStatus)4009 ? ObsConnection.WrongPassword : ObsConnection.NotRunning);
    }

    private async Task ReadLoopAsync(ClientWebSocket socket, Task refresh, CancellationToken ct)
    {
        while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            var message = await ReceiveAsync(socket, ct);
            if (message is null)
            {
                return;
            }

            switch (message["op"]?.GetValue<int>())
            {
                case 7:
                    var id = message["d"]?["requestId"]?.GetValue<string>();
                    if (id is not null && _pending.TryGetValue(id, out var pending))
                    {
                        // State reads are applied here, in socket order, so a later event always wins over an older read.
                        pending.Apply?.Invoke(message["d"]!.AsObject());
                        pending.Done.TrySetResult(message["d"]!.AsObject());
                    }

                    break;
                case 5:
                    OnEvent(message["d"]!.AsObject());
                    break;
            }
        }

        await refresh;
    }

    private void OnEvent(JsonObject e)
    {
        var data = e["eventData"] as JsonObject;
        var state = State;
        switch (e["eventType"]?.GetValue<string>())
        {
            case "StreamStateChanged":
                SetState(state with { Streaming = data?["outputActive"]?.GetValue<bool>() == true });
                break;
            case "RecordStateChanged":
                SetState(state with { Recording = data?["outputActive"]?.GetValue<bool>() == true });
                break;
            case "CurrentProgramSceneChanged":
                SetState(state with { CurrentScene = data?["sceneName"]?.GetValue<string>() });
                break;
            case "InputMuteStateChanged":
                var input = data?["inputName"]?.GetValue<string>();
                if (input is not null)
                {
                    var muted = new Dictionary<string, bool>(state.InputMuted, StringComparer.Ordinal) { [input] = data!["inputMuted"]?.GetValue<bool>() == true };
                    SetState(state with { InputMuted = muted });
                }

                break;
            case "ExitStarted":
                SetState(ObsState.Disconnected with { Connection = ObsConnection.NotRunning });
                break;
        }
    }

    /// <summary>Reads the current stream, record, scene and watched input states after connecting.</summary>
    private async Task RefreshAsync(CancellationToken ct)
    {
        try
        {
            SetState(State with { InputMuted = new Dictionary<string, bool>(StringComparer.Ordinal) });
            await SendRequestAsync("GetStreamStatus", null, ct, r => Read(r, d => State with { Streaming = d["outputActive"]?.GetValue<bool>() == true }));
            await SendRequestAsync("GetRecordStatus", null, ct, r => Read(r, d => State with { Recording = d["outputActive"]?.GetValue<bool>() == true }));
            await SendRequestAsync("GetCurrentProgramScene", null, ct, r => Read(r, d => State with
            {
                CurrentScene = d["sceneName"]?.GetValue<string>() ?? d["currentProgramSceneName"]?.GetValue<string>(),
            }));
            foreach (var input in _watchedInputs())
            {
                await SendRequestAsync("GetInputMute", new JsonObject { ["inputName"] = input }, ct, r => Read(r, d => State with
                {
                    InputMuted = new Dictionary<string, bool>(State.InputMuted, StringComparer.Ordinal) { [input] = d["inputMuted"]?.GetValue<bool>() == true },
                }));
            }
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException or InvalidOperationException)
        {
            _log.LogDebug("Reading OBS state failed: {Message}", ex.Message);
        }
    }

    /// <summary>Applies a successful state read to the current state.</summary>
    private void Read(JsonObject response, Func<JsonObject, ObsState> update)
    {
        if (response["requestStatus"]?["result"]?.GetValue<bool>() == true && response["responseData"] is JsonObject data)
        {
            SetState(update(data));
        }
    }

    private async Task SendAsync(ClientWebSocket socket, int op, JsonObject d, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(new JsonObject { ["op"] = op, ["d"] = d }.ToJsonString());
        await _sendGate.WaitAsync(ct);
        try
        {
            await socket.SendAsync(bytes, WebSocketMessageType.Text, true, ct);
        }
        finally
        {
            _sendGate.Release();
        }
    }

    private static async Task<JsonObject?> ReceiveAsync(ClientWebSocket socket, CancellationToken ct)
    {
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();
        while (true)
        {
            WebSocketReceiveResult result;
            try
            {
                result = await socket.ReceiveAsync(buffer, ct);
            }
            catch (WebSocketException)
            {
                return null;
            }

            if (result.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            message.Write(buffer, 0, result.Count);
            if (message.Length > 4 * 1024 * 1024)
            {
                return null;
            }

            if (result.EndOfMessage)
            {
                return JsonNode.Parse(message.ToArray()) as JsonObject;
            }
        }
    }

    private void SetState(ObsState state)
    {
        lock (_gate)
        {
            if (Equals(_state, state) && ReferenceEquals(_state.InputMuted, state.InputMuted))
            {
                return;
            }

            _state = state;
        }

        StateChanged?.Invoke(this, state);
    }

    private async Task StopLoopAsync()
    {
        var run = _run;
        var loop = _loop;
        _run = null;
        _loop = null;
        if (run is null)
        {
            return;
        }

        await run.CancelAsync();
        if (loop is not null)
        {
            try
            {
                await loop;
            }
            catch (OperationCanceledException)
            {
                // Stopping.
            }
        }

        run.Dispose();
    }
}
