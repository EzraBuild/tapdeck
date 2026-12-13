using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace Tapdeck.Core.Network;

public enum NetworkKind
{
    Ethernet,
    WiFi,
    Other,
}

/// <summary>What we need to know about one network adapter. Built from the OS, or by hand in tests.</summary>
public sealed record AdapterInfo(
    string Id,
    string Name,
    string Description,
    NetworkInterfaceType Type,
    OperationalStatus Status,
    IReadOnlyList<IPAddress> Addresses,
    IReadOnlyList<IPAddress> Gateways);

/// <summary>An IPv4 address a phone could reach this PC on, with how likely it is to be the right one.</summary>
public sealed record NetworkCandidate(
    string AdapterId,
    string AdapterName,
    string Description,
    NetworkKind Kind,
    IPAddress Address,
    IPAddress? Gateway,
    bool LikelyVirtual,
    int Score);

public static partial class NetworkCandidates
{
    [GeneratedRegex(
        "vmware|virtualbox|hyper-v|vethernet|wsl|docker|tailscale|zerotier|wireguard|openvpn|tap-windows|npcap|loopback|bluetooth|virtual|vpn|hamachi|radmin",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VirtualPattern();

    /// <summary>Ranks adapters so the first candidate is the address to put in the QR code.</summary>
    public static IReadOnlyList<NetworkCandidate> Rank(IEnumerable<AdapterInfo> adapters)
    {
        ArgumentNullException.ThrowIfNull(adapters);
        var result = new List<NetworkCandidate>();
        foreach (var adapter in adapters)
        {
            if (adapter.Status != OperationalStatus.Up
                || adapter.Type is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
            {
                continue;
            }

            var gateway = adapter.Gateways.FirstOrDefault(g =>
                g.AddressFamily == AddressFamily.InterNetwork && !g.Equals(IPAddress.Any));
            var kind = adapter.Type switch
            {
                NetworkInterfaceType.Wireless80211 => NetworkKind.WiFi,
                NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetT
                    or NetworkInterfaceType.FastEthernetFx or NetworkInterfaceType.Ethernet3Megabit => NetworkKind.Ethernet,
                _ => NetworkKind.Other,
            };
            var likelyVirtual = VirtualPattern().IsMatch(adapter.Name) || VirtualPattern().IsMatch(adapter.Description);

            foreach (var address in adapter.Addresses)
            {
                if (address.AddressFamily != AddressFamily.InterNetwork || IsLinkLocal(address) || IPAddress.IsLoopback(address))
                {
                    continue;
                }

                var score = 0;
                if (gateway is not null)
                {
                    score += 100;
                }

                if (kind != NetworkKind.Other)
                {
                    score += 30;
                }

                if (kind == NetworkKind.Ethernet)
                {
                    score += 5;
                }

                if (IsPrivate(address))
                {
                    score += 20;
                }

                if (likelyVirtual)
                {
                    score -= 200;
                }

                result.Add(new NetworkCandidate(adapter.Id, adapter.Name, adapter.Description, kind, address, gateway, likelyVirtual, score));
            }
        }

        return result
            .OrderByDescending(c => c.Score)
            .ThenBy(c => c.AdapterName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Reads the adapters from the operating system and ranks them.</summary>
    public static IReadOnlyList<NetworkCandidate> Discover() => Rank(ReadSystemAdapters());

    public static IEnumerable<AdapterInfo> ReadSystemAdapters()
    {
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            IPInterfaceProperties props;
            try
            {
                props = nic.GetIPProperties();
            }
            catch (NetworkInformationException)
            {
                continue;
            }

            yield return new AdapterInfo(
                nic.Id,
                nic.Name,
                nic.Description,
                nic.NetworkInterfaceType,
                nic.OperationalStatus,
                props.UnicastAddresses.Select(u => u.Address).ToList(),
                props.GatewayAddresses.Select(g => g.Address).ToList());
        }
    }

    public static bool IsPrivate(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var b = address.GetAddressBytes();
        return b.Length == 4 && (b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168));
    }

    private static bool IsLinkLocal(IPAddress address)
    {
        var b = address.GetAddressBytes();
        return b.Length == 4 && b[0] == 169 && b[1] == 254;
    }
}
