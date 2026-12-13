using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

// Tray icon + Kestrel (LAN) + an optional WebView2 window, to measure idle memory.
// Usage: MemorySpike.exe [port]. Tray menu: Open editor window / Close editor window / Quit.
var port = args.Length > 0 ? int.Parse(args[0]) : 47801;
var builder = WebApplication.CreateSlimBuilder();
builder.Logging.ClearProviders();
builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
var web = builder.Build();
web.UseWebSockets();
web.MapGet("/", () => Results.Content("<!doctype html><title>editor</title><h1>Editor placeholder</h1>", "text/html"));
var actions = new Dictionary<string, Action>();
web.MapGet("/do/{name}", (string name) => { if (!actions.TryGetValue(name, out var a)) return Results.NotFound(); a(); return Results.Ok(); });
await web.StartAsync();

ApplicationConfiguration.Initialize();
using var tray = new NotifyIcon { Icon = SystemIcons.Application, Text = "Tapdeck memory spike", Visible = true };
Form? editor = null;
var menu = new ContextMenuStrip();
menu.Items.Add("Open editor window", null, async (_, _) =>
{
    if (editor is not null) return;
    editor = new Form { Text = "Editor", Width = 1100, Height = 720 };
    var view = new WebView2 { Dock = DockStyle.Fill };
    editor.Controls.Add(view);
    editor.FormClosed += (_, _) => { view.Dispose(); editor = null; GC.Collect(); };
    editor.Show();
    var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Path.GetTempPath(), "tapdeck-memspike-wv2"));
    await view.EnsureCoreWebView2Async(env);
    view.CoreWebView2.Navigate($"http://127.0.0.1:{port}/");
});
menu.Items.Add("Close editor window", null, (_, _) => editor?.Close());
menu.Items.Add("Quit", null, (_, _) => Application.Exit());
tray.ContextMenuStrip = menu;
actions["open"] = () => menu.Invoke(() => menu.Items[0].PerformClick());
actions["close"] = () => menu.Invoke(() => menu.Items[1].PerformClick());
actions["quit"] = () => menu.Invoke(Application.Exit);
_ = menu.Handle;
Application.Run();
await web.StopAsync();
