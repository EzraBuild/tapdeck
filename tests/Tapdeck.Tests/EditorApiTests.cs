using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Tapdeck.App.Platform;
using Tapdeck.Core.Actions;
using Tapdeck.Core.Network;
using Tapdeck.Core.Server;

namespace Tapdeck.Tests;

public sealed class EditorApiTests : IAsyncLifetime
{
    private readonly TempDir _dir = new();
    private readonly RecordingActionRunner _actions = new();
    private bool _firewallAllowed;
    private TapdeckServer _server = null!;
    private HttpClient _http = null!;
    private HttpClientHandler _handler = null!;

    private string Editor => $"http://127.0.0.1:{_server.Options.EditorPort}";

    public async ValueTask InitializeAsync()
    {
        var options = new TapdeckServerOptions
        {
            DataDir = _dir.Path,
            DeckPort = Ports.Free(),
            EditorPort = Ports.Free(),
            DeckBindAddress = IPAddress.Loopback,
            Networks = () => [],
            Editor = new EditorServices
            {
                Images = new WindowsImages(),
                FirewallCheck = () => new FirewallView(_firewallAllowed ? "Allowed" : "Blocked", true, "Public", "test", !_firewallAllowed),
                FirewallAllow = () => _firewallAllowed = true,
                Version = "9.9.9",
            },
        };
        _server = new TapdeckServer(options, _actions);
        await _server.StartAsync(TestContext.Current.CancellationToken);
        _handler = new HttpClientHandler { CookieContainer = new CookieContainer() };
        _http = new HttpClient(_handler);
        using var login = await _http.GetAsync(_server.EditorUrl, TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        _handler.Dispose();
        await _server.DisposeAsync();
        _dir.Dispose();
    }

    [Fact]
    public async Task Test_on_this_pc_runs_the_key_and_reports_the_result()
    {
        _actions.Result = k => k.Id == "mic" ? ActionResult.Fail("No microphone found.") : ActionResult.Success;

        var mic = await _http.PostAsync(Editor + "/api/keys/mic/test", null, TestContext.Current.CancellationToken);
        var body = await mic.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.False(body.GetProperty("ok").GetBoolean());
        Assert.Equal("No microphone found.", body.GetProperty("error").GetString());

        using var missing = await _http.PostAsync(Editor + "/api/keys/nope/test", null, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Uploaded_pictures_become_small_png_icons_served_to_phones()
    {
        using var big = new Bitmap(800, 400);
        using (var g = Graphics.FromImage(big))
        {
            g.Clear(Color.OrangeRed);
        }

        using var jpeg = new MemoryStream();
        big.Save(jpeg, System.Drawing.Imaging.ImageFormat.Jpeg);
        using var upload = await _http.PostAsync(Editor + "/api/images", new ByteArrayContent(jpeg.ToArray()), TestContext.Current.CancellationToken);
        var icon = (await upload.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("icon").GetString()!;
        Assert.Matches("^image:[a-f0-9]{32}\\.png$", icon);

        // The phone loads it from the deck port; it is at most 256 px wide.
        using var phone = new HttpClient();
        var png = await phone.GetByteArrayAsync($"http://127.0.0.1:{_server.Options.DeckPort}/img/{icon["image:".Length..]}", TestContext.Current.CancellationToken);
        using var image = Image.FromStream(new MemoryStream(png));
        Assert.Equal(256, image.Width);
        Assert.Equal(128, image.Height);
    }

    [Fact]
    public async Task Svg_and_junk_uploads_are_refused_with_a_reason()
    {
        var svg = "<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>"u8.ToArray();
        using var svgUpload = await _http.PostAsync(Editor + "/api/images", new ByteArrayContent(svg), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, svgUpload.StatusCode);
        var errors = await svgUpload.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.StartsWith("SVG isn't supported", errors.GetProperty("errors")[0].GetString(), StringComparison.Ordinal);

        using var junk = await _http.PostAsync(Editor + "/api/images", new ByteArrayContent([1, 2, 3, 4]), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, junk.StatusCode);
    }

    [Fact]
    public async Task Takes_an_icon_from_an_app()
    {
        var notepad = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "notepad.exe");
        using var response = await _http.PostAsJsonAsync(Editor + "/api/images/from-app", new { path = notepad }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var missing = await _http.PostAsJsonAsync(Editor + "/api/images/from-app", new { path = @"C:\Nope\missing.exe" }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, missing.StatusCode);
    }

    [Fact]
    public async Task Firewall_status_and_fix_go_through_the_platform_hooks()
    {
        var before = await _http.GetFromJsonAsync<JsonElement>(Editor + "/api/status", TestContext.Current.CancellationToken);
        Assert.Equal("Blocked", before.GetProperty("firewall").GetProperty("verdict").GetString());

        using var fix = await _http.PostAsync(Editor + "/api/firewall/allow", null, TestContext.Current.CancellationToken);
        var after = await fix.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Equal("Allowed", after.GetProperty("firewall").GetProperty("verdict").GetString());
        Assert.Equal("9.9.9", after.GetProperty("version").GetString());
    }

    [Fact]
    public async Task Settings_can_be_read_and_changed()
    {
        var settings = await _http.GetFromJsonAsync<JsonElement>(Editor + "/api/settings", TestContext.Current.CancellationToken);
        Assert.True(settings.GetProperty("wifiKeepAwake").GetBoolean());

        using var patch = await _http.PatchAsJsonAsync(Editor + "/api/settings", new { wifiKeepAwake = false }, TestContext.Current.CancellationToken);
        var changed = await patch.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.False(changed.GetProperty("wifiKeepAwake").GetBoolean());
        Assert.False(_server.Settings.Current.WifiKeepAwake);
    }

    [Fact]
    public async Task Icons_and_art_need_the_editor_cookie_on_the_editor_port()
    {
        using var anonymous = new HttpClient();
        using var response = await anonymous.GetAsync(Editor + "/img/whatever.png", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}

public class WifiKeepAwakeTests
{
    [Fact]
    public async Task Sends_to_the_gateway_only_while_wanted()
    {
        using var gateway = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var port = ((IPEndPoint)gateway.Client.LocalEndPoint!).Port;
        var wanted = false;
        using var keepAwake = new WifiKeepAwake(() => wanted, () => IPAddress.Loopback, port);

        keepAwake.Update();
        Assert.False(keepAwake.Running);

        wanted = true;
        keepAwake.Update();
        Assert.True(keepAwake.Running);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var packet = await gateway.ReceiveAsync(timeout.Token);
        Assert.Equal([0], packet.Buffer);

        wanted = false;
        keepAwake.Update();
        Assert.False(keepAwake.Running);
    }

    [Fact]
    public void Never_runs_without_a_wifi_gateway()
    {
        using var keepAwake = new WifiKeepAwake(() => true, () => null);
        keepAwake.Update();
        Assert.False(keepAwake.Running);
    }
}
