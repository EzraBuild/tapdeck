using System.Net;
using System.Net.NetworkInformation;
using Tapdeck.Core.Network;

namespace Tapdeck.Tests;

public class NetworkCandidatesTests
{
    private static AdapterInfo Adapter(string name, string description, NetworkInterfaceType type, string ip, string? gateway = null, OperationalStatus status = OperationalStatus.Up) =>
        new(name, name, description, type, status, [IPAddress.Parse(ip)], gateway is null ? [] : [IPAddress.Parse(gateway)]);

    [Fact]
    public void Picks_wifi_with_gateway_over_vmware_adapters()
    {
        // The adapters on the dev PC this was measured on.
        var ranked = NetworkCandidates.Rank(
        [
            Adapter("VMware Network Adapter VMnet1", "VMware Virtual Ethernet Adapter for VMnet1", NetworkInterfaceType.Ethernet, "192.168.6.1"),
            Adapter("VMware Network Adapter VMnet8", "VMware Virtual Ethernet Adapter for VMnet8", NetworkInterfaceType.Ethernet, "192.168.234.1"),
            Adapter("Wi-Fi", "Killer Wi-Fi 6 AX1650i", NetworkInterfaceType.Wireless80211, "192.168.1.8", "192.168.1.1"),
        ]);

        Assert.Equal("192.168.1.8", ranked[0].Address.ToString());
        Assert.Equal(NetworkKind.WiFi, ranked[0].Kind);
        Assert.All(ranked.Skip(1), c => Assert.True(c.LikelyVirtual));
    }

    [Fact]
    public void Prefers_ethernet_over_wifi_when_both_have_a_gateway()
    {
        var ranked = NetworkCandidates.Rank(
        [
            Adapter("Wi-Fi", "Intel Wi-Fi", NetworkInterfaceType.Wireless80211, "192.168.1.20", "192.168.1.1"),
            Adapter("Ethernet", "Realtek PCIe GbE", NetworkInterfaceType.Ethernet, "192.168.1.21", "192.168.1.1"),
        ]);

        Assert.Equal("192.168.1.21", ranked[0].Address.ToString());
    }

    [Fact]
    public void Ranks_vpn_and_hyperv_below_the_real_lan()
    {
        var ranked = NetworkCandidates.Rank(
        [
            Adapter("Tailscale", "Tailscale Tunnel", NetworkInterfaceType.Unknown, "100.101.102.103", "100.100.100.100"),
            Adapter("vEthernet (WSL)", "Hyper-V Virtual Ethernet Adapter", NetworkInterfaceType.Ethernet, "172.20.0.1"),
            Adapter("Ethernet", "Intel I219-V", NetworkInterfaceType.Ethernet, "10.0.0.5", "10.0.0.1"),
        ]);

        Assert.Equal("10.0.0.5", ranked[0].Address.ToString());
    }

    [Fact]
    public void Skips_down_loopback_link_local_and_ipv6()
    {
        var ranked = NetworkCandidates.Rank(
        [
            Adapter("Ethernet 2", "Unplugged", NetworkInterfaceType.Ethernet, "192.168.50.2", "192.168.50.1", OperationalStatus.Down),
            Adapter("Loopback", "Software Loopback Interface 1", NetworkInterfaceType.Loopback, "127.0.0.1"),
            Adapter("Ethernet 3", "No DHCP", NetworkInterfaceType.Ethernet, "169.254.10.20"),
            Adapter("Wi-Fi", "Intel Wi-Fi", NetworkInterfaceType.Wireless80211, "fe80::1"),
        ]);

        Assert.Empty(ranked);
    }

    [Theory]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.255.255", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("192.168.0.1", true)]
    [InlineData("8.8.8.8", false)]
    public void Knows_private_ranges(string ip, bool expected)
    {
        Assert.Equal(expected, NetworkCandidates.IsPrivate(IPAddress.Parse(ip)));
    }
}
