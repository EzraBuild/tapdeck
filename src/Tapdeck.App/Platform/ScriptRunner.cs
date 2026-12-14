using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Tapdeck.Core.Actions;

namespace Tapdeck.App.Platform;

/// <summary>
/// Runs a command that was set up on the PC. Hidden by default, with a timeout, and the last line of
/// its error output shown on the key when it fails.
/// </summary>
public sealed class ScriptRunner : IScriptRunner
{
    private const int MaxCapture = 8 * 1024;

    public async Task<ActionResult> RunAsync(ScriptRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var workingDir = string.IsNullOrWhiteSpace(request.WorkingDir)
            ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            : Environment.ExpandEnvironmentVariables(request.WorkingDir);
        if (!Directory.Exists(workingDir))
        {
            return ActionResult.Fail($"The folder {workingDir} doesn't exist.");
        }

        var info = Build(request, workingDir);
        Process process;
        try
        {
            process = Process.Start(info) ?? throw new InvalidOperationException("No process started.");
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return ActionResult.Fail($"Couldn't start {request.Shell}: {ex.Message}");
        }

        using (process)
        {
            if (request.ShowWindow)
            {
                // The user watches it in its own window; nothing to wait for.
                return ActionResult.Success;
            }

            var stdout = new BoundedText(MaxCapture);
            var stderr = new BoundedText(MaxCapture);
            process.OutputDataReceived += (_, e) => stdout.Add(e.Data);
            process.ErrorDataReceived += (_, e) => stderr.Add(e.Data);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(request.Timeout);
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                    // Already exited.
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                return ActionResult.Fail($"Stopped after {request.Timeout.TotalSeconds:0} seconds without finishing.");
            }

            if (process.ExitCode == 0)
            {
                return ActionResult.Success;
            }

            var detail = stderr.LastLine ?? stdout.LastLine;
            return ActionResult.Fail(detail is null ? $"Exited with code {process.ExitCode}." : $"Exited with code {process.ExitCode}: {detail}");
        }
    }

    internal static ProcessStartInfo Build(ScriptRequest request, string workingDir)
    {
        ProcessStartInfo info;
        if (request.Shell == "powershell")
        {
            info = new ProcessStartInfo("powershell.exe")
            {
                ArgumentList = { "-NoLogo", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", request.Command },
            };
            if (request.ShowWindow)
            {
                info.ArgumentList.Insert(0, "-NoExit");
                info.ArgumentList.Remove("-NonInteractive");
            }
        }
        else
        {
            // /d skips AutoRun, /s keeps the quotes in the command as typed.
            info = new ProcessStartInfo("cmd.exe", $"/d /s {(request.ShowWindow ? "/k" : "/c")} \"{request.Command}\"");
        }

        info.WorkingDirectory = workingDir;
        if (request.ShowWindow)
        {
            info.UseShellExecute = true;
        }
        else
        {
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            info.StandardOutputEncoding = Encoding.UTF8;
            info.StandardErrorEncoding = Encoding.UTF8;
        }

        return info;
    }

    private sealed class BoundedText(int max)
    {
        private readonly object _gate = new();
        private int _size;

        public string? LastLine { get; private set; }

        public void Add(string? line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            lock (_gate)
            {
                if (_size > max)
                {
                    return;
                }

                _size += line.Length;
                LastLine = line.Trim().Length > 160 ? line.Trim()[..160] + "\u2026" : line.Trim();
            }
        }
    }
}
