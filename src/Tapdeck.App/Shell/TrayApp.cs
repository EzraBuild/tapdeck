using System.Diagnostics;
using Microsoft.Extensions.Logging;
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

    public TrayApp(TapdeckServer server, ILogger log)
    {
        _server = server;
        _log = log;
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        var menu = new ContextMenuStrip();
        menu.Items.Add("Connect a phone", null, (_, _) => OpenEditor("pair"));
        menu.Items.Add("Edit deck", null, (_, _) => OpenEditor(null));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Quit Tapdeck", null, (_, _) => ExitThread());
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
        _server.Pairing.DevicePaired += OnDevicePaired;
    }

    /// <summary>Called by a second launch of Tapdeck: show the user something instead of starting twice.</summary>
    public void ShowFromSecondInstance() => _ui.Post(_ => OpenEditor(_server.Pairing.Devices.Count == 0 ? "pair" : null), null);

    public void ShowFirstRunHint() =>
        _ui.Post(_ => _icon.ShowBalloonTip(8000, "Tapdeck is running", "Click the Tapdeck icon to connect your phone.", ToolTipIcon.Info), null);

    protected override void ExitThreadCore()
    {
        _server.Pairing.DevicePaired -= OnDevicePaired;
        _icon.Visible = false;
        _icon.Dispose();
        base.ExitThreadCore();
    }

    private void OnDevicePaired(object? sender, PairedDevice device) =>
        _ui.Post(_ => _icon.ShowBalloonTip(
            6000,
            "Phone connected",
            $"{device.Name} can now control this PC. If this wasn't you, remove it in Tapdeck.",
            ToolTipIcon.Info), null);

    private void OpenEditor(string? view)
    {
        var url = _server.EditorUrl + (view is null ? "" : "#" + view);
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            _log.LogError(ex, "Could not open the editor");
            _icon.ShowBalloonTip(6000, "Couldn't open the editor", "Open this address in your browser: " + _server.EditorUrl, ToolTipIcon.Warning);
        }
    }
}
