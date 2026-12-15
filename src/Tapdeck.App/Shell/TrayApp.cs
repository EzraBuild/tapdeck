using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Tapdeck.App.Platform;
using Tapdeck.Core.Pairing;
using Tapdeck.Core.Server;

namespace Tapdeck.App.Shell;

/// <summary>The tray icon and its menu. Owns nothing but the icon; the server runs on its own.</summary>
internal sealed class TrayApp : ApplicationContext
{
    private readonly TapdeckServer _server;
    private readonly ILogger _log;
    private readonly NotifyIcon _icon;
    private readonly SynchronizationContext _ui;
    private readonly string _dataDir;
    private readonly Updater _updater;
    private readonly ToolStripMenuItem _startWithWindows;
    private readonly ToolStripMenuItem _update;
    private readonly ToolStripMenuItem _status;
    private Action? _balloonClick;

    public TrayApp(TapdeckServer server, ILogger log, string dataDir, Updater updater)
    {
        _server = server;
        _log = log;
        _dataDir = dataDir;
        _updater = updater;
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();

        var connect = new ToolStripMenuItem("Connect a phone", null, (_, _) => OpenEditor("pair")) { Font = new Font(SystemFonts.MenuFont ?? Control.DefaultFont, FontStyle.Bold) };
        _status = new ToolStripMenuItem("") { Enabled = false };
        _startWithWindows = new ToolStripMenuItem("Start with Windows", null, (_, _) => ToggleStartWithWindows())
        {
            Checked = server.Settings.Current.StartWithWindows,
            Enabled = StartWithWindows.IsInstalled(Environment.ProcessPath),
            ToolTipText = StartWithWindows.IsInstalled(Environment.ProcessPath) ? null : "Available in the installed app.",
        };
        _update = new ToolStripMenuItem("Check for updates", null, async (_, _) => await UpdateClickedAsync());
        var menu = new ContextMenuStrip();
        menu.Items.AddRange(
        [
            _status,
            new ToolStripSeparator(),
            connect,
            new ToolStripMenuItem("Edit deck", null, (_, _) => OpenEditor(null)),
            new ToolStripSeparator(),
            _startWithWindows,
            _update,
            new ToolStripMenuItem("Open log folder", null, (_, _) => OpenFolder(Path.Combine(_dataDir, "logs"))),
            new ToolStripSeparator(),
            new ToolStripMenuItem("Quit Tapdeck", null, (_, _) => ExitThread()),
        ]);
        menu.Opening += (_, _) => RefreshStatus();

        _icon = new NotifyIcon
        {
            Icon = AppIcon.Load(),
            Text = "Tapdeck",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                OpenEditor(_server.Pairing.Devices.Count == 0 ? "pair" : null);
            }
        };
        _icon.BalloonTipClicked += (_, _) => _balloonClick?.Invoke();
        _server.Pairing.DevicePaired += OnDevicePaired;
        _server.Phones.PhonesChanged += OnPhonesChanged;
        _updater.Ready += OnUpdateReady;
        RefreshStatus();
    }

    /// <summary>Called by a second launch of Tapdeck: show the user something instead of starting twice.</summary>
    public void ShowFromSecondInstance() => _ui.Post(_ => OpenEditor(_server.Pairing.Devices.Count == 0 ? "pair" : null), null);

    public void ShowFirstRunHint() =>
        Balloon("Tapdeck is running", "Click here, or the Tapdeck icon, to connect your phone.", ToolTipIcon.Info, () => OpenEditor("pair"));

    /// <summary>Phones would be blocked: say so before the user scans and wonders why nothing happens.</summary>
    public void ShowFirewallWarning(string reason) =>
        Balloon("Phones can't reach this PC yet", $"Windows Firewall: {reason} Click to fix it.", ToolTipIcon.Warning, () => OpenEditor("pair"));

    protected override void ExitThreadCore()
    {
        _server.Pairing.DevicePaired -= OnDevicePaired;
        _server.Phones.PhonesChanged -= OnPhonesChanged;
        _updater.Ready -= OnUpdateReady;
        _icon.Visible = false;
        _icon.Dispose();
        base.ExitThreadCore();
    }

    private void Balloon(string title, string text, ToolTipIcon icon, Action? onClick) =>
        _ui.Post(_ =>
        {
            _balloonClick = onClick;
            _icon.ShowBalloonTip(8000, title, text, icon);
        }, null);

    private void RefreshStatus()
    {
        var connected = _server.Phones.Phones.Select(p => p.DeviceId).Distinct(StringComparer.Ordinal).Count();
        var phones = connected == 1 ? "1 phone connected" : $"{connected} phones connected";
        _status.Text = $"Tapdeck {_updater.CurrentVersion} · {phones}";
        // NotifyIcon text is limited to 63 characters.
        var tip = $"Tapdeck · {phones}";
        _icon.Text = tip.Length <= 63 ? tip : tip[..63];
    }

    private void OnPhonesChanged(object? sender, EventArgs e) => _ui.Post(_ => RefreshStatus(), null);

    private void OnDevicePaired(object? sender, PairedDevice device) =>
        Balloon("Phone connected", $"{device.Name} can now control this PC. If this wasn't you, remove it in Tapdeck.", ToolTipIcon.Info, () => OpenEditor("pair"));

    private void OnUpdateReady(object? sender, string version) =>
        _ui.Post(_ =>
        {
            _update.Text = $"Restart to update to {version}";
            Balloon("Update ready", $"Tapdeck {version} is downloaded. Restart Tapdeck to install it, or it installs next time it starts.", ToolTipIcon.Info, _updater.RestartToUpdate);
        }, null);

    private async Task UpdateClickedAsync()
    {
        if (_updater.ReadyVersion is not null)
        {
            _updater.RestartToUpdate();
            return;
        }

        _update.Enabled = false;
        _update.Text = "Checking for updates…";
        var message = await _updater.CheckAsync();
        _update.Enabled = true;
        if (_updater.ReadyVersion is null)
        {
            _update.Text = "Check for updates";
            Balloon("Updates", message, ToolTipIcon.Info, null);
        }
    }

    private void ToggleStartWithWindows()
    {
        var enabled = !_startWithWindows.Checked;
        _server.Settings.Update(s => s.StartWithWindows = enabled);
        StartWithWindows.Apply(enabled, Environment.ProcessPath);
        _startWithWindows.Checked = enabled;
    }

    /// <summary>Opens the editor window (its own process), or brings it forward if it's open.</summary>
    private void OpenEditor(string? view)
    {
        var url = _server.EditorUrl + (view is null ? "" : "#" + view);
        var exe = Environment.ProcessPath;
        try
        {
            if (exe is null || !exe.EndsWith("Tapdeck.exe", StringComparison.OrdinalIgnoreCase))
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
                return;
            }

            var info = new ProcessStartInfo(exe) { UseShellExecute = false };
            foreach (var arg in new[] { "--editor", "--url", url, "--data-dir", _dataDir })
            {
                info.ArgumentList.Add(arg);
            }

            Process.Start(info)?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            _log.LogError(ex, "Could not open the editor");
            Balloon("Couldn't open the editor", "Open this address in your browser: " + _server.EditorUrl, ToolTipIcon.Warning, null);
        }
    }

    private void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            _log.LogError(ex, "Could not open {Path}", path);
        }
    }
}
