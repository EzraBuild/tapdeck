using System.Globalization;
using System.Net;

namespace Tapdeck.Core.Server;

/// <summary>Host and Origin checks that stop other websites from talking to Tapdeck (including DNS rebinding).</summary>
public static class RequestGuards
{
    /// <summary>
    /// The deck accepts a Host that is an IP literal, localhost, or this PC's own .local name.
    /// A DNS-rebinding attack arrives with the attacker's host name, so it is refused here.
    /// </summary>
    public static bool IsAllowedDeckHost(string? host, int port, string? localName)
    {
        if (!TrySplitHost(host, out var name, out var hostPort) || (hostPort is not null && hostPort != port))
        {
            return false;
        }

        return IPAddress.TryParse(name.Trim('[', ']'), out _)
            || string.Equals(name, "localhost", StringComparison.OrdinalIgnoreCase)
            || (localName is not null && string.Equals(name, localName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The editor only accepts loopback host names on its own port.</summary>
    public static bool IsAllowedEditorHost(string? host, int port)
    {
        if (!TrySplitHost(host, out var name, out var hostPort) || hostPort != port)
        {
            return false;
        }

        return name is "127.0.0.1" or "[::1]" || string.Equals(name, "localhost", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A WebSocket must come from a page served by the same host.</summary>
    public static bool IsSameOrigin(string? origin, string? host) =>
        !string.IsNullOrEmpty(origin) && !string.IsNullOrEmpty(host)
        && string.Equals(origin, "http://" + host, StringComparison.OrdinalIgnoreCase);

    internal static bool TrySplitHost(string? host, out string name, out int? port)
    {
        name = "";
        port = null;
        if (string.IsNullOrWhiteSpace(host) || host.Length > 255)
        {
            return false;
        }

        var value = host.Trim();
        string rest;
        if (value.StartsWith('['))
        {
            var close = value.IndexOf(']', StringComparison.Ordinal);
            if (close < 0)
            {
                return false;
            }

            name = value[..(close + 1)];
            rest = value[(close + 1)..];
        }
        else
        {
            var colon = value.IndexOf(':', StringComparison.Ordinal);
            if (colon != value.LastIndexOf(':'))
            {
                // A Host header carries IPv6 in brackets; anything else with several colons is malformed.
                return false;
            }

            name = colon < 0 ? value : value[..colon];
            rest = colon < 0 ? "" : value[colon..];
        }

        if (rest.Length > 0)
        {
            if (rest[0] != ':' || !int.TryParse(rest[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var p) || p is < 1 or > 65535)
            {
                return false;
            }

            port = p;
        }

        return name.Length > 0;
    }
}
