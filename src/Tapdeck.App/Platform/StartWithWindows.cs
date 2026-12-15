using Microsoft.Win32;

namespace Tapdeck.App.Platform;

/// <summary>
/// Starts Tapdeck when the user signs in, through the per-user Run key (no admin needed). Only for an
/// installed copy. It points at Velopack's launcher (%LocalAppData%\Tapdeck\Tapdeck.exe), which
/// survives updates and applies any downloaded update before starting the app.
/// </summary>
public static class StartWithWindows
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Tapdeck";

    /// <summary>True when this exe is an installed copy (not a dev build or a portable folder).</summary>
    public static bool IsInstalled(string? exePath) =>
        exePath is not null && exePath.Contains(@"\current\", StringComparison.OrdinalIgnoreCase)
        && File.Exists(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(exePath)!)!, "Update.exe"));

    /// <summary>The launcher next to current\, or the exe itself if there is none.</summary>
    public static string CommandFor(string exePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        var root = Path.GetDirectoryName(Path.GetDirectoryName(exePath));
        var launcher = root is null ? null : Path.Combine(root, "Tapdeck.exe");
        var target = launcher is not null && File.Exists(launcher) ? launcher : exePath;
        return $"\"{target}\" --startup";
    }

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) is string;
    }

    /// <summary>Makes the Run key match the setting. Does nothing for a dev build.</summary>
    public static void Apply(bool enabled, string? exePath)
    {
        if (!IsInstalled(exePath))
        {
            return;
        }

        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        if (enabled)
        {
            key.SetValue(ValueName, CommandFor(exePath!));
        }
        else if (key.GetValue(ValueName) is not null)
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }

    /// <summary>Called by the uninstaller.</summary>
    public static void Remove()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
