using System.ComponentModel;
using System.Diagnostics;
using Tapdeck.Core.Actions;

namespace Tapdeck.App.Platform;

/// <summary>Opens apps, files, folders and URLs the way double-clicking them in Explorer would.</summary>
public sealed class WindowsLauncher : ILauncher
{
    public ActionResult Open(string target, string? args)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        var value = Environment.ExpandEnvironmentVariables(target.Trim().Trim('"'));
        var kind = Classify(value);
        if (kind == TargetKind.Path && !File.Exists(value) && !Directory.Exists(value))
        {
            return ActionResult.Fail($"Can't find {Path.GetFileName(value.TrimEnd('\\'))}. Is it installed, or was it moved?");
        }

        try
        {
            var info = new ProcessStartInfo(value) { UseShellExecute = true };
            if (!string.IsNullOrWhiteSpace(args) && kind == TargetKind.Path && File.Exists(value))
            {
                info.Arguments = args;
            }

            if (kind == TargetKind.Path)
            {
                info.WorkingDirectory = Directory.Exists(value) ? value : Path.GetDirectoryName(value) ?? "";
            }

            using var process = Process.Start(info);
            return ActionResult.Success;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1155)
        {
            return ActionResult.Fail("No app on this PC opens that kind of link or file.");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return ActionResult.Fail("Cancelled on the PC.");
        }
        catch (Win32Exception ex)
        {
            return ActionResult.Fail($"Windows couldn't open it: {ex.Message}");
        }
    }

    public enum TargetKind
    {
        Url,
        Shell,
        Path,
    }

    /// <summary>URLs (https:, mailto:, obsstudio: ...), shell: folders and apps, or file system paths.</summary>
    internal static TargetKind Classify(string value)
    {
        if (value.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
        {
            return TargetKind.Shell;
        }

        var colon = value.IndexOf(':', StringComparison.Ordinal);
        // "C:\..." has a one-letter scheme; real URL schemes are longer.
        return colon > 1 && value[..colon].All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.')
            ? TargetKind.Url
            : TargetKind.Path;
    }
}
