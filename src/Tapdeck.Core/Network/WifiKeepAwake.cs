using System.Net;
using System.Net.Sockets;

namespace Tapdeck.Core.Network;

/// <summary>
/// Keeps the PC's Wi-Fi adapter out of power-save while a deck is on screen, by sending a 1-byte UDP
/// packet to the default gateway every 50 ms (spike 01: p95 to the router fell from 47-66 ms to 14 ms).
/// It never runs on Ethernet, and stops as soon as no deck is visible.
/// </summary>
public sealed class WifiKeepAwake : IDisposable
{
    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(50);

    private readonly Func<bool> _wanted;
    private readonly Func<IPAddress?> _wifiGateway;
    private readonly int _port;
    private readonly object _gate = new();
    private Timer? _timer;
    private Socket? _socket;
    private IPEndPoint? _target;

    /// <param name="wanted">True while the setting is on and a deck is on screen.</param>
    /// <param name="wifiGateway">The gateway of the Wi-Fi network phones use, or null when that network isn't Wi-Fi.</param>
    /// <param name="port">UDP port on the gateway: the discard port, so the router just drops it.</param>
    public WifiKeepAwake(Func<bool> wanted, Func<IPAddress?> wifiGateway, int port = 9)
    {
        _wanted = wanted;
        _wifiGateway = wifiGateway;
        _port = port;
    }

    public bool Running
    {
        get
        {
            lock (_gate)
            {
                return _timer is not null;
            }
        }
    }

    /// <summary>Call when a phone's visibility, the network or the setting changes.</summary>
    public void Update()
    {
        var gateway = _wanted() ? _wifiGateway() : null;
        lock (_gate)
        {
            if (gateway is null)
            {
                StopLocked();
                return;
            }

            _target = new IPEndPoint(gateway, _port);
            if (_timer is not null)
            {
                return;
            }

            _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            _timer = new Timer(_ => Tick(), null, TimeSpan.Zero, Interval);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            StopLocked();
        }
    }

    private static readonly byte[] Payload = [0];

    private void Tick()
    {
        Socket? socket;
        IPEndPoint? target;
        lock (_gate)
        {
            socket = _socket;
            target = _target;
        }

        if (socket is null || target is null)
        {
            return;
        }

        try
        {
            socket.SendTo(Payload, target);
        }
        catch (SocketException)
        {
            // Network gone; the next network change calls Update().
        }
        catch (ObjectDisposedException)
        {
            // Stopped between the check and the send.
        }
    }

    private void StopLocked()
    {
        _timer?.Dispose();
        _timer = null;
        _socket?.Dispose();
        _socket = null;
    }
}
