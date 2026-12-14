using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Tapdeck.Core.Actions;
using Tapdeck.Core.Model;
using Tapdeck.Core.Pairing;
using Tapdeck.Core.Protocol;

namespace Tapdeck.Core.Server;

/// <summary>A connected, authenticated phone.</summary>
public sealed record ConnectedPhone(string ConnectionId, string DeviceId, string Address, bool Visible);

/// <summary>Talks to phones over WebSocket: pairing, hello, presses, pings, and pushes deck and state changes.</summary>
public sealed class PhoneHub
{
    private readonly PairingService _pairing;
    private readonly IActionRunner _actions;
    private readonly KeyStateStore _states;
    private readonly Func<Deck> _deck;
    private readonly Func<PcInfo> _pc;
    private readonly ILogger _log;
    private readonly TimeSpan _idleTimeout;
    private readonly RateLimiter _pairLimiter;
    private readonly RateLimiter _helloLimiter;
    private readonly ConcurrentDictionary<string, Connection> _connections = new(StringComparer.Ordinal);

    public PhoneHub(
        PairingService pairing,
        IActionRunner actions,
        KeyStateStore states,
        Func<Deck> deck,
        Func<PcInfo> pc,
        ILogger log,
        TimeSpan? idleTimeout = null,
        TimeProvider? time = null)
    {
        _pairing = pairing;
        _actions = actions;
        _states = states;
        _deck = deck;
        _pc = pc;
        _log = log;
        _idleTimeout = idleTimeout ?? TimeSpan.FromSeconds(30);
        _pairLimiter = new RateLimiter(capacity: 5, perSecond: 5.0 / 60, time);
        _helloLimiter = new RateLimiter(capacity: 20, perSecond: 20.0 / 60, time);
        _states.Changed += (_, changed) => Broadcast(Outbound.States(changed));
        _pairing.DeviceRevoked += (_, device) => Disconnect(device.Id, Outbound.Revoked());
    }

    /// <summary>Raised when a phone connects, disconnects or changes visibility.</summary>
    public event EventHandler? PhonesChanged;

    public IReadOnlyList<ConnectedPhone> Phones =>
        _connections.Values
            .Where(c => c.DeviceId is not null)
            .Select(c => new ConnectedPhone(c.Id, c.DeviceId!, c.Address, c.Visible))
            .ToList();

    /// <summary>True when at least one phone is showing the deck right now.</summary>
    public bool AnyVisible => _connections.Values.Any(c => c.DeviceId is not null && c.Visible);

    public void DeckChanged(Deck deck) => Broadcast(Outbound.Deck(PhoneView.From(deck)));

    public async Task HandleAsync(WebSocket socket, string address, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(socket);
        var connection = new Connection(socket, address);
        _connections[connection.Id] = connection;
        var sender = connection.RunSenderAsync(stopping);
        try
        {
            await ReceiveLoopAsync(connection, stopping);
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
        {
            _log.LogDebug("Phone {Address} disconnected: {Message}", address, ex.Message);
        }
        finally
        {
            _connections.TryRemove(connection.Id, out _);
            connection.Complete();
            await sender;
            if (connection.DeviceId is not null)
            {
                PhonesChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private async Task ReceiveLoopAsync(Connection connection, CancellationToken stopping)
    {
        var buffer = new byte[Inbound.MaxBytes];
        var messageLimiter = new RateLimiter(capacity: 60, perSecond: 30);
        while (connection.Socket.State == WebSocketState.Open)
        {
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(stopping);
            idle.CancelAfter(_idleTimeout);
            var (count, type) = await ReadMessageAsync(connection.Socket, buffer, idle.Token);
            if (type == WebSocketMessageType.Close)
            {
                await connection.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye");
                return;
            }

            if (count < 0)
            {
                await connection.CloseAsync(WebSocketCloseStatus.MessageTooBig, "Message too large");
                return;
            }

            if (!messageLimiter.TryTake(connection.Id))
            {
                // Over the limit: drop silently rather than act on a flood.
                continue;
            }

            var message = type == WebSocketMessageType.Text ? Inbound.Parse(buffer.AsSpan(0, count)) : null;
            if (message is null)
            {
                continue;
            }

            if (!await HandleMessageAsync(connection, message, stopping))
            {
                return;
            }
        }
    }

    /// <summary>Returns false when the connection should end.</summary>
    private async Task<bool> HandleMessageAsync(Connection c, Inbound message, CancellationToken stopping)
    {
        switch (message)
        {
            case PingMessage ping:
                c.Send(Outbound.Pong(ping.Seq));
                return true;

            case PairMessage pair:
                return await PairAsync(c, pair);

            case HelloMessage hello:
                return await HelloAsync(c, hello);

            case PressMessage press when c.DeviceId is not null:
                _ = PressAsync(c, press, stopping);
                return true;

            case VisibleMessage visible when c.DeviceId is not null:
                c.Visible = visible.On;
                PhonesChanged?.Invoke(this, EventArgs.Empty);
                return true;

            default:
                return true;
        }
    }

    private async Task<bool> PairAsync(Connection c, PairMessage pair)
    {
        if (pair.Version != ProtocolInfo.Version)
        {
            return await DenyAsync(c, "version", "Tapdeck on your PC needs an update to match this deck. Reload the page.");
        }

        if (!_pairLimiter.TryTake(c.Address))
        {
            return await DenyAsync(c, "rate-limited", "Too many pairing attempts. Wait a minute and scan again.");
        }

        var result = _pairing.Pair(pair.Code, pair.Name, c.Address);
        switch (result.Failure)
        {
            case PairFailure.None:
                c.Send(Outbound.Paired(result.Device!.Id, result.Secret!));
                Authenticated(c, result.Device);
                return true;
            case PairFailure.CodeExpired:
                return await DenyAsync(c, "code-expired", "This QR code has expired. Show the QR code on your PC again and scan the new one.");
            case PairFailure.TooManyDevices:
                return await DenyAsync(c, "too-many", $"This PC already has {PairingService.MaxDevices} paired phones. Remove one in Tapdeck on your PC.");
            default:
                return await DenyAsync(c, "code-invalid", "This QR code was already used or replaced. Scan the code on your PC again.");
        }
    }

    private async Task<bool> HelloAsync(Connection c, HelloMessage hello)
    {
        if (hello.Version != ProtocolInfo.Version)
        {
            return await DenyAsync(c, "version", "Tapdeck on your PC was updated. Reload the page.");
        }

        if (!_helloLimiter.TryTake(c.Address))
        {
            return await DenyAsync(c, "rate-limited", "Too many attempts. Wait a minute.");
        }

        var device = _pairing.Authenticate(hello.Device, hello.Key);
        if (device is null)
        {
            return await DenyAsync(c, "unknown", "This phone isn't paired with this PC any more. Scan the QR code in Tapdeck on your PC to pair again.");
        }

        Authenticated(c, device);
        return true;
    }

    private void Authenticated(Connection c, PairedDevice device)
    {
        c.DeviceId = device.Id;
        c.Visible = true;
        _pairing.Touch(device.Id, c.Address);
        c.Send(Outbound.Welcome(device.Id, PhoneView.From(_deck()), _states.Snapshot(), _pc()));
        PhonesChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task PressAsync(Connection c, PressMessage press, CancellationToken stopping)
    {
        var key = _deck().FindKey(press.KeyId);
        if (key is null)
        {
            c.Send(Outbound.Ack(press.Seq, false, "This button was removed. The deck will refresh."));
            c.Send(Outbound.Deck(PhoneView.From(_deck())));
            return;
        }

        if (ActionTypes.IsNavigation(key.Action.Type))
        {
            c.Send(Outbound.Ack(press.Seq, true, null));
            return;
        }

        ActionResult result;
        try
        {
            result = await _actions.RunAsync(key, stopping);
        }
        catch (OperationCanceledException)
        {
            return;
        }
#pragma warning disable CA1031 // A failing action must be reported to the phone, whatever it threw.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _log.LogError(ex, "Action for key {Key} threw", key.Id);
            result = ActionResult.Fail("Something went wrong on the PC. Details are in Tapdeck's log.");
        }

        if (result.Ok)
        {
            _states.ClearError(key.Id);
        }
        else
        {
            _states.SetError(key.Id, result.Error ?? "Failed");
        }

        c.Send(Outbound.Ack(press.Seq, result.Ok, result.Error));
    }

    private static async Task<bool> DenyAsync(Connection c, string reason, string text)
    {
        c.Send(Outbound.Denied(reason, text));
        c.Complete();
        await c.CloseAsync(WebSocketCloseStatus.PolicyViolation, reason);
        return false;
    }

    private void Broadcast(string json)
    {
        foreach (var c in _connections.Values)
        {
            if (c.DeviceId is not null)
            {
                c.Send(json);
            }
        }
    }

    private void Disconnect(string deviceId, string finalMessage)
    {
        foreach (var c in _connections.Values.Where(c => c.DeviceId == deviceId))
        {
            c.Send(finalMessage);
            c.Complete();
            _ = c.CloseAsync(WebSocketCloseStatus.PolicyViolation, "revoked");
        }
    }

    /// <summary>Reads one whole message. Returns a count of -1 when it is larger than the buffer.</summary>
    private static async Task<(int Count, WebSocketMessageType Type)> ReadMessageAsync(WebSocket socket, byte[] buffer, CancellationToken ct)
    {
        var count = 0;
        while (true)
        {
            if (count == buffer.Length)
            {
                return (-1, WebSocketMessageType.Text);
            }

            var result = await socket.ReceiveAsync(buffer.AsMemory(count), ct);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return (0, WebSocketMessageType.Close);
            }

            count += result.Count;
            if (result.EndOfMessage)
            {
                return (count, result.MessageType);
            }
        }
    }

    private sealed class Connection(WebSocket socket, string address)
    {
        private readonly Channel<string> _outbox = Channel.CreateBounded<string>(new BoundedChannelOptions(256)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });

        private int _closing;

        public string Id { get; } = Guid.NewGuid().ToString("N");

        public WebSocket Socket { get; } = socket;

        public string Address { get; } = address;

        public string? DeviceId { get; set; }

        public bool Visible { get; set; }

        public void Send(string json) => _outbox.Writer.TryWrite(json);

        public void Complete() => _outbox.Writer.TryComplete();

        public async Task RunSenderAsync(CancellationToken ct)
        {
            try
            {
                await foreach (var json in _outbox.Reader.ReadAllAsync(ct))
                {
                    if (Socket.State != WebSocketState.Open)
                    {
                        return;
                    }

                    await Socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, ct);
                }
            }
            catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or ObjectDisposedException)
            {
                // The connection is going away; nothing left to send to.
            }
        }

        public async Task CloseAsync(WebSocketCloseStatus status, string reason)
        {
            if (Interlocked.Exchange(ref _closing, 1) == 1)
            {
                return;
            }

            // Let queued messages (denied, revoked) go out first.
            await Task.Delay(50);
            try
            {
                if (Socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                    await Socket.CloseOutputAsync(status, reason, timeout.Token);
                }
            }
            catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or ObjectDisposedException)
            {
                Socket.Abort();
            }
        }
    }
}
