using Tapdeck.App.Platform;

namespace Tapdeck.Tests;

public class FirewallTests
{
    private const string Exe = @"C:\Users\me\AppData\Local\Tapdeck\current\Tapdeck.exe";
    private static readonly FirewallState PublicOn = new(FirewallProfiles.Public, FirewallProfiles.Domain | FirewallProfiles.Private | FirewallProfiles.Public, FirewallProfiles.Domain | FirewallProfiles.Private | FirewallProfiles.Public);

    private static FirewallRule Rule(bool allow, FirewallProfiles profiles, string? app = Exe, string? ports = null, int protocol = Firewall.ProtocolTcp, bool enabled = true, bool inbound = true) =>
        new("rule", enabled, inbound, allow, profiles, protocol, app, ports);

    [Fact]
    public void Blocked_when_no_rule_and_firewall_on()
    {
        var report = Firewall.Evaluate(PublicOn, [], Exe, 47800);
        Assert.Equal(FirewallVerdict.Blocked, report.Verdict);
    }

    [Fact]
    public void Private_only_allow_rule_does_not_help_on_a_public_network()
    {
        // What the Windows "allow access" prompt creates by default.
        var report = Firewall.Evaluate(PublicOn, [Rule(allow: true, FirewallProfiles.Private)], Exe, 47800);
        Assert.Equal(FirewallVerdict.Blocked, report.Verdict);
    }

    [Fact]
    public void Allowed_by_our_rule_on_public()
    {
        var report = Firewall.Evaluate(PublicOn, [Rule(allow: true, FirewallProfiles.Private | FirewallProfiles.Public, ports: "47800")], Exe, 47800);
        Assert.Equal(FirewallVerdict.Allowed, report.Verdict);
    }

    [Fact]
    public void Block_rule_wins_over_allow_rule()
    {
        var report = Firewall.Evaluate(PublicOn,
        [
            Rule(allow: true, FirewallProfiles.Public),
            Rule(allow: false, FirewallProfiles.Public, protocol: Firewall.ProtocolAny),
        ], Exe, 47800);
        Assert.Equal(FirewallVerdict.Blocked, report.Verdict);
    }

    [Fact]
    public void Ignores_rules_for_other_programs_disabled_rules_and_outbound_rules()
    {
        var report = Firewall.Evaluate(PublicOn,
        [
            Rule(allow: false, FirewallProfiles.Public, app: @"C:\Other\app.exe"),
            Rule(allow: false, FirewallProfiles.Public, enabled: false),
            Rule(allow: false, FirewallProfiles.Public, inbound: false),
            Rule(allow: true, FirewallProfiles.Public),
        ], Exe, 47800);
        Assert.Equal(FirewallVerdict.Allowed, report.Verdict);
    }

    [Fact]
    public void Allowed_when_the_firewall_is_off_for_the_active_profile()
    {
        var off = new FirewallState(FirewallProfiles.Public, FirewallProfiles.Domain, FirewallProfiles.Domain);
        var report = Firewall.Evaluate(off, [], Exe, 47800);
        Assert.Equal(FirewallVerdict.Allowed, report.Verdict);
        Assert.False(report.FirewallOn);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("*", true)]
    [InlineData("47800", true)]
    [InlineData("80,443,47800", true)]
    [InlineData("47000-48000", true)]
    [InlineData("80,443", false)]
    [InlineData("48000-49000", false)]
    public void Matches_port_lists(string? ports, bool expected)
    {
        Assert.Equal(expected, Firewall.PortsInclude(ports, 47800));
    }

    [Fact]
    public void Allow_rule_is_scoped_to_the_local_subnet()
    {
        var args = Firewall.AllowRuleArguments(Exe, 47800);
        Assert.Contains("remoteip=localsubnet", args, StringComparison.Ordinal);
        Assert.Contains("localport=47800", args, StringComparison.Ordinal);
        Assert.Contains($"program=\"{Exe}\"", args, StringComparison.Ordinal);
    }
}
