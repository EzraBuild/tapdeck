using System.Diagnostics;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

var port = args.Length > 0 ? int.Parse(args[0]) : 47800;
var builder = WebApplication.CreateSlimBuilder(args);
builder.Logging.ClearProviders();
builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
var app = builder.Build();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15) });
var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "index.html"));
app.MapGet("/", () => Results.Content(html, "text/html"));
var serverTimes = new List<double>();
app.Map("/ws", async ctx =>
{
    if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
    using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
    var buf = new byte[4096];
    while (ws.State == WebSocketState.Open)
    {
        var r = await ws.ReceiveAsync(buf, ctx.RequestAborted);
        if (r.MessageType == WebSocketMessageType.Close) break;
        var sw = Stopwatch.StartNew();
        using var doc = JsonDocument.Parse(buf.AsMemory(0, r.Count));
        var t = doc.RootElement.GetProperty("t").GetString();
        if (t == "press")
        {
            Input.TapF24();
            var seq = doc.RootElement.GetProperty("seq").GetInt32();
            var us = sw.Elapsed.TotalMicroseconds;
            lock (serverTimes) serverTimes.Add(us);
            var ack = Encoding.UTF8.GetBytes($"{{\"t\":\"ack\",\"seq\":{seq},\"us\":{us:F0}}}");
            await ws.SendAsync(ack, WebSocketMessageType.Text, true, ctx.RequestAborted);
        }
        else if (t == "ping")
        {
            var ts = doc.RootElement.GetProperty("ts").GetDouble();
            await ws.SendAsync(Encoding.UTF8.GetBytes($"{{\"t\":\"pong\",\"ts\":{ts}}}"), WebSocketMessageType.Text, true, ctx.RequestAborted);
        }
    }
});
app.MapGet("/server-stats", () =>
{
    double[] s; lock (serverTimes) s = serverTimes.OrderBy(x => x).ToArray();
    double P(double p) => s.Length == 0 ? 0 : s[Math.Min(s.Length - 1, (int)Math.Ceiling(p * s.Length) - 1)];
    return Results.Json(new { n = s.Length, p50us = P(0.5), p95us = P(0.95), p99us = P(0.99), maxus = s.LastOrDefault() });
});
Console.WriteLine($"Listening on {port}");
app.Run();

static class Input
{
    [StructLayout(LayoutKind.Sequential)]
    struct INPUT { public uint type; public KEYBDINPUT ki; public ulong pad; }
    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint n, INPUT[] inputs, int size);
    public static void TapF24()
    {
        var inputs = new[]
        {
            new INPUT { type = 1, ki = new KEYBDINPUT { wVk = 0x87 } },
            new INPUT { type = 1, ki = new KEYBDINPUT { wVk = 0x87, dwFlags = 2 } },
        };
        SendInput(2, inputs, Marshal.SizeOf<INPUT>());
    }
}
