using System.Net.NetworkInformation;

namespace Tapdeck.Core.Network;

/// <summary>
/// Picks a TCP port nobody else listens on, on any address. Windows lets another program bind
/// 127.0.0.1:port next to our 0.0.0.0:port without an error (spike 02), so we check first.
/// </summary>
public static class PortPicker
{
    public static int Pick(int preferred, int searchCount = 100, Func<int, bool>? isTaken = null, int[]? avoid = null)
    {
        isTaken ??= IsTaken;
        for (var port = preferred; port < preferred + searchCount && port <= 65535; port++)
        {
            if (avoid is not null && avoid.Contains(port))
            {
                continue;
            }

            if (!isTaken(port))
            {
                return port;
            }
        }

        throw new InvalidOperationException($"No free port between {preferred} and {preferred + searchCount - 1}.");
    }

    public static bool IsTaken(int port) =>
        IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == port);
}
