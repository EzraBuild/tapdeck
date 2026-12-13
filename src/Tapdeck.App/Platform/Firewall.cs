using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Tapdeck.App.Platform;

[Flags]
public enum FirewallProfiles
{
    None = 0,
    Domain = 1,
    Private = 2,
    Public = 4,
}

public enum FirewallVerdict
{
    /// <summary>Phones can connect.</summary>
    Allowed,

    /// <summary>A rule blocks Tapdeck, or nothing allows it and inbound is blocked by default.</summary>
    Blocked,

    /// <summary>We could not read the firewall (policy locked down, COM failure).</summary>
    Unknown,
}

public sealed record FirewallState(FirewallProfiles Active, FirewallProfiles Enabled, FirewallProfiles DefaultBlock);

public sealed record FirewallRule(
    string Name,
    bool Enabled,
    bool Inbound,
    bool Allow,
    FirewallProfiles Profiles,
    int Protocol,
    string? ApplicationName,
    string? LocalPorts);

public sealed record FirewallReport(
    FirewallVerdict Verdict,
    FirewallProfiles ActiveProfiles,
    bool FirewallOn,
    string Reason);

/// <summary>Reads Windows Firewall through the HNetCfg.FwPolicy2 COM object. Reading needs no admin rights.</summary>
public static class Firewall
{
    public const string RuleName = "Tapdeck (phones on this network)";

    private const int DirectionIn = 1;
    private const int ActionBlock = 0;
    private const int ActionAllow = 1;
    public const int ProtocolTcp = 6;
    public const int ProtocolAny = 256;

    public static FirewallReport Check(string programPath, int port)
    {
        try
        {
            var type = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
            if (type is null)
            {
                return new FirewallReport(FirewallVerdict.Unknown, FirewallProfiles.None, true, "The firewall service is not available.");
            }

            dynamic policy = Activator.CreateInstance(type)!;
            var active = (FirewallProfiles)(int)policy.CurrentProfileTypes;
            var enabled = FirewallProfiles.None;
            var defaultBlock = FirewallProfiles.None;
            foreach (var profile in new[] { FirewallProfiles.Domain, FirewallProfiles.Private, FirewallProfiles.Public })
            {
                if ((bool)policy.FirewallEnabled[(int)profile])
                {
                    enabled |= profile;
                }

                if ((int)policy.DefaultInboundAction[(int)profile] == ActionBlock)
                {
                    defaultBlock |= profile;
                }
            }

            var rules = new List<FirewallRule>();
            foreach (dynamic rule in policy.Rules)
            {
                rules.Add(new FirewallRule(
                    (string)rule.Name,
                    (bool)rule.Enabled,
                    (int)rule.Direction == DirectionIn,
                    (int)rule.Action == ActionAllow,
                    (FirewallProfiles)(int)rule.Profiles,
                    (int)rule.Protocol,
                    (string?)rule.ApplicationName,
                    (string?)rule.LocalPorts));
            }

            return Evaluate(new FirewallState(active, enabled, defaultBlock), rules, programPath, port);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            return new FirewallReport(FirewallVerdict.Unknown, FirewallProfiles.None, true, ex.Message);
        }
    }

    /// <summary>Decides whether phones can reach Tapdeck. Block rules win over allow rules, as in Windows.</summary>
    public static FirewallReport Evaluate(FirewallState state, IEnumerable<FirewallRule> rules, string programPath, int port)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(rules);
        var active = state.Active;
        var on = (state.Enabled & active) != 0;
        if (!on)
        {
            return new FirewallReport(FirewallVerdict.Allowed, active, false, "Windows Firewall is off for this network.");
        }

        var allowed = false;
        foreach (var rule in rules)
        {
            if (!rule.Enabled || !rule.Inbound || (rule.Profiles & active) == 0 || !AppliesTo(rule, programPath, port))
            {
                continue;
            }

            if (!rule.Allow)
            {
                return new FirewallReport(FirewallVerdict.Blocked, active, true, $"The firewall rule \"{rule.Name}\" blocks Tapdeck.");
            }

            allowed = true;
        }

        if (allowed)
        {
            return new FirewallReport(FirewallVerdict.Allowed, active, true, "A firewall rule allows Tapdeck.");
        }

        return (state.DefaultBlock & state.Enabled & active) == 0
            ? new FirewallReport(FirewallVerdict.Allowed, active, true, "This network allows incoming connections by default.")
            : new FirewallReport(FirewallVerdict.Blocked, active, true, "No firewall rule allows Tapdeck on this network yet.");
    }

    private static bool AppliesTo(FirewallRule rule, string programPath, int port)
    {
        var app = rule.ApplicationName;
        if (!string.IsNullOrEmpty(app) && !SamePath(app, programPath))
        {
            return false;
        }

        if (rule.Protocol != ProtocolTcp && rule.Protocol != ProtocolAny)
        {
            return false;
        }

        // A rule with neither a program nor a port would match everything; Windows treats it the same way.
        return PortsInclude(rule.Protocol == ProtocolAny ? "*" : rule.LocalPorts, port);
    }

    private static bool SamePath(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetFullPath(Environment.ExpandEnvironmentVariables(a)), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>Matches a firewall port list such as "*", "80,443" or "47000-48000".</summary>
    public static bool PortsInclude(string? ports, int port)
    {
        if (string.IsNullOrWhiteSpace(ports) || ports.Trim() == "*")
        {
            return true;
        }

        foreach (var part in ports.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var dash = part.IndexOf('-', StringComparison.Ordinal);
            if (dash > 0
                && int.TryParse(part[..dash], NumberStyles.Integer, CultureInfo.InvariantCulture, out var lo)
                && int.TryParse(part[(dash + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var hi))
            {
                if (port >= lo && port <= hi)
                {
                    return true;
                }
            }
            else if (int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var single) && single == port)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Arguments for netsh to allow phones on the local subnet, on Private and Public networks.
    /// Public is included because many home networks are marked Public by mistake; LocalSubnet keeps it local.
    /// </summary>
    public static string AllowRuleArguments(string programPath, int port) =>
        string.Create(CultureInfo.InvariantCulture,
            $"advfirewall firewall add rule name=\"{RuleName}\" dir=in action=allow program=\"{programPath}\" protocol=TCP localport={port} remoteip=localsubnet profile=private,public,domain enable=yes");

    /// <summary>Shows one UAC prompt (for Microsoft's netsh) and adds the allow rule. Returns false if the user said no.</summary>
    public static bool RequestAllowRule(string programPath, int port)
    {
        var script = $"advfirewall firewall delete rule name=\"{RuleName}\"";
        var info = new ProcessStartInfo("cmd.exe", $"/c netsh {script} >nul 2>&1 & netsh {AllowRuleArguments(programPath, port)}")
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        try
        {
            using var p = Process.Start(info);
            if (p is null)
            {
                return false;
            }

            p.WaitForExit(30_000);
            return p.HasExited && p.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // ERROR_CANCELLED: the user declined the UAC prompt.
            return false;
        }
    }
}
