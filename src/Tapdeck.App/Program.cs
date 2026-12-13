using System.Globalization;
using Tapdeck.App.Platform;
using Tapdeck.Core.Network;

namespace Tapdeck.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--diagnose")
        {
            return Diagnose();
        }

        ApplicationConfiguration.Initialize();
        return 0;
    }

    /// <summary>Prints what setup would see on this PC: adapters, firewall, elevation.</summary>
    private static int Diagnose()
    {
        var inv = CultureInfo.InvariantCulture;
        Console.WriteLine("Network candidates (first is used for the QR code):");
        foreach (var c in NetworkCandidates.Discover())
        {
            Console.WriteLine(string.Format(inv, "  {0,4}  {1,-15} {2,-8} gw={3,-15} virtual={4}  {5} ({6})",
                c.Score, c.Address, c.Kind, c.Gateway, c.LikelyVirtual, c.AdapterName, c.Description));
        }

        var exe = Environment.ProcessPath ?? "Tapdeck.exe";
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var fw = Firewall.Check(exe, 47800);
        Console.WriteLine(string.Format(inv, "Firewall: {0} on {1} (firewall on: {2}) in {3} ms. {4}",
            fw.Verdict, fw.ActiveProfiles, fw.FirewallOn, sw.ElapsedMilliseconds, fw.Reason));
        Console.WriteLine(string.Format(inv, "Tapdeck integrity: {0}", Elevation.Current));

        var levels = System.Diagnostics.Process.GetProcesses()
            .Select(p => { using (p) { return (p.ProcessName, Level: Elevation.GetIntegrity(p.Id)); } })
            .GroupBy(x => x.Level)
            .Select(g => string.Format(inv, "{0}={1}", g.Key, g.Count()));
        Console.WriteLine("Process integrity levels: " + string.Join(", ", levels));
        var fg = Elevation.GetForegroundTarget();
        Console.WriteLine(fg is null ? "Foreground: none" : string.Format(inv, "Foreground: {0} ({1}) blocked={2}", fg.ProcessName, fg.Integrity, fg.InputBlocked));
        return 0;
    }
}
