using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Tapdeck.App.Shell;

/// <summary>
/// The editor, in its own process (`Tapdeck.exe --editor`), so closing it gives all of WebView2's
/// memory back and the tray app stays small (spike 02). Without the WebView2 runtime it opens the
/// default browser instead.
/// </summary>
internal sealed partial class EditorWindow : Form
{
    private const int DwmUseImmersiveDarkMode = 20;

    public const string ShowEventName = "Local\\Tapdeck.Editor.Show";
    public const string ShowPairEventName = "Local\\Tapdeck.Editor.ShowPair";
    private const string MutexName = "Local\\Tapdeck.Editor";

    private readonly Uri _url;
    private readonly string _profileDir;
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(5, 5, 5) };

    private EditorWindow(Uri url, string profileDir)
    {
        _url = url;
        _profileDir = profileDir;
        Text = "Tapdeck";
        Icon = AppIcon.Load();
        BackColor = Color.FromArgb(5, 5, 5);
        MinimumSize = new Size(420, 560);
        StartPosition = FormStartPosition.CenterScreen;
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1440, 900);
        Size = new Size(Math.Min(1360, area.Width - 80), Math.Min(880, area.Height - 80));
        Controls.Add(_web);
        Load += async (_, _) => await StartAsync();
        HandleCreated += (_, _) =>
        {
            // A dark title bar to match the editor (Windows 10 20H1 and later; ignored elsewhere).
            var on = 1;
            _ = DwmSetWindowAttribute(Handle, DwmUseImmersiveDarkMode, ref on, sizeof(int));
        };
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>Entry point for `Tapdeck.exe --editor --url ... --data-dir ...`.</summary>
    public static int Run(string url, string dataDir)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Host != "127.0.0.1")
        {
            return 2;
        }

        using var instance = new Mutex(true, MutexName, out var first);
        if (!first)
        {
            // Already open: bring it forward, on the pairing view if that's what was asked for.
            using var show = EventWaitHandle.OpenExisting(uri.Fragment == "#pair" ? ShowPairEventName : ShowEventName);
            show.Set();
            return 0;
        }

        ApplicationConfiguration.Initialize();
        using var window = new EditorWindow(uri, Path.Combine(dataDir, "webview2"));
        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        using var showPairEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowPairEventName);
        var watcher = new Thread(() =>
        {
            var handles = new WaitHandle[] { showEvent, showPairEvent };
            while (true)
            {
                var which = WaitHandle.WaitAny(handles);
                window.BeginInvoke(() => window.BringForward(which == 1 ? "#pair" : null));
            }
        })
        {
            IsBackground = true,
            Name = "Editor show listener",
        };
        watcher.Start();
        Application.Run(window);
        return 0;
    }

    private void BringForward(string? fragment)
    {
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }

        Activate();
        if (fragment is not null && _web.CoreWebView2 is { } core)
        {
            _ = core.ExecuteScriptAsync($"location.hash = '{fragment}'");
        }
    }

    private async Task StartAsync()
    {
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(null, _profileDir);
            await _web.EnsureCoreWebView2Async(env);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            OpenInBrowser(_url);
            Close();
            return;
        }

        var core = _web.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDevToolsEnabled = Debugger.IsAttached;
        core.Settings.IsZoomControlEnabled = true;
        // Links out of the editor (help, the deck URL) open in the user's browser, never in here.
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var target))
            {
                OpenInBrowser(target);
            }
        };
        core.NavigationStarting += (_, e) =>
        {
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var target) && (target.Host != _url.Host || target.Port != _url.Port))
            {
                e.Cancel = true;
                OpenInBrowser(target);
            }
        };
        core.DocumentTitleChanged += (_, _) => Text = string.IsNullOrWhiteSpace(core.DocumentTitle) ? "Tapdeck" : core.DocumentTitle;
        core.Navigate(_url.ToString());
    }

    private static void OpenInBrowser(Uri url)
    {
        if (url.Scheme is not ("http" or "https"))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(url.ToString()) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // No browser registered; nothing more we can do from here.
        }
    }
}
