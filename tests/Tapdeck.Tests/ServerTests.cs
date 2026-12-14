using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Tapdeck.Core.Actions;
using Tapdeck.Core.Model;
using Tapdeck.Core.Network;
using Tapdeck.Core.Server;

namespace Tapdeck.Tests;

/// <summary>Runs the real server on loopback and talks to it like a phone and like the editor.</summary>
public sealed class ServerTests : IAsyncLifetime
{
    private readonly TempDir _dir = new();
    private readonly RecordingActionRunner _actions = new();
    private TapdeckServer _server = null!;

    private string DeckOrigin => $"http://127.0.0.1:{_server.Options.DeckPort}";

    public async ValueTask InitializeAsync()
    {
        var options = new TapdeckServerOptions
        {
            DataDir = _dir.Path,
            DeckPort = Ports.Free(),
            EditorPort = Ports.Free(),
            DeckBindAddress = IPAddress.Loopback,
            PcName = "TESTPC",
            PhoneIdleTimeout = TimeSpan.FromSeconds(2),
            Networks = () => NetworkCandidates.Rank(
            [
                new AdapterInfo("wifi", "Wi-Fi", "Test Wi-Fi", System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211,
                    System.Net.NetworkInformation.OperationalStatus.Up, [IPAddress.Parse("10.0.0.5")], [IPAddress.Parse("10.0.0.1")]),
            ]),
        };
        _server = new TapdeckServer(options, _actions);
        await _server.StartAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
        _dir.Dispose();
    }

    [Fact]
    public async Task A_phone_pairs_with_the_qr_code_then_presses_a_key()
    {
        await using var phone = await PhoneClient.ConnectAsync(DeckOrigin);
        await phone.SendAsync(new { t = "pair", v = 1, code = _server.Pairing.CurrentCode.Code, name = "Test phone" });

        using var paired = await phone.ReceiveAsync("paired");
        using var welcome = await phone.ReceiveAsync("welcome");
        Assert.Equal(3, welcome.RootElement.GetProperty("deck").GetProperty("columns").GetInt32());
        Assert.Equal("TESTPC", welcome.RootElement.GetProperty("pc").GetProperty("name").GetString());

        await phone.SendAsync(new { t = "press", k = "mic", s = 1 });
        using var ack = await phone.ReceiveAsync("ack");
        Assert.True(ack.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal(["mic"], _actions.Pressed);
    }

    [Fact]
    public async Task A_paired_phone_reconnects_with_its_key()
    {
        var (device, key) = await PairAsync();

        await using var phone = await PhoneClient.ConnectAsync(DeckOrigin);
        await phone.SendAsync(new { t = "hello", v = 1, device, key });

        using var welcome = await phone.ReceiveAsync("welcome");
        Assert.Equal(device, welcome.RootElement.GetProperty("device").GetString());
    }

    [Fact]
    public async Task A_wrong_key_is_denied_and_the_socket_closes()
    {
        await using var phone = await PhoneClient.ConnectAsync(DeckOrigin);
        await phone.SendAsync(new { t = "hello", v = 1, device = "nobody", key = "guess" });

        using var denied = await phone.ReceiveAsync("denied");
        Assert.Equal("unknown", denied.RootElement.GetProperty("reason").GetString());
        Assert.True(await phone.WaitClosedAsync());
    }

    [Fact]
    public async Task Presses_before_pairing_do_nothing()
    {
        await using var phone = await PhoneClient.ConnectAsync(DeckOrigin);
        await phone.SendAsync(new { t = "press", k = "mic", s = 1 });
        await phone.SendAsync(new { t = "ping", s = 9 });

        using var pong = await phone.ReceiveAsync("pong");
        Assert.Empty(_actions.Pressed);
    }

    [Fact]
    public async Task Revoking_a_device_cuts_it_off_at_once()
    {
        var (device, key) = await PairAsync();
        await using var phone = await PhoneClient.ConnectAsync(DeckOrigin);
        await phone.SendAsync(new { t = "hello", v = 1, device, key });
        using var welcome = await phone.ReceiveAsync("welcome");

        Assert.True(_server.Pairing.Revoke(device));

        using var revoked = await phone.ReceiveAsync("revoked");
        Assert.True(await phone.WaitClosedAsync());
    }

    [Fact]
    public async Task A_failed_action_is_acked_with_the_error_and_shown_on_the_key()
    {
        _actions.Result = _ => ActionResult.Fail("OBS isn't running.");
        var (device, key) = await PairAsync();
        await using var phone = await PhoneClient.ConnectAsync(DeckOrigin);
        await phone.SendAsync(new { t = "hello", v = 1, device, key });
        using var welcome = await phone.ReceiveAsync("welcome");

        await phone.SendAsync(new { t = "press", k = "mic", s = 4 });

        using var state = await phone.ReceiveAsync("state");
        Assert.Equal("OBS isn't running.", state.RootElement.GetProperty("states").GetProperty("mic").GetProperty("error").GetString());
        using var ack = await phone.ReceiveAsync("ack");
        Assert.False(ack.RootElement.GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task Deck_changes_reach_connected_phones()
    {
        var (device, key) = await PairAsync();
        await using var phone = await PhoneClient.ConnectAsync(DeckOrigin);
        await phone.SendAsync(new { t = "hello", v = 1, device, key });
        using var welcome = await phone.ReceiveAsync("welcome");

        var deck = DefaultDeck.Create();
        deck.Pages[0].Name = "Changed";
        Assert.Empty(_server.UpdateDeck(deck));

        using var update = await phone.ReceiveAsync("deck");
        Assert.Equal("Changed", update.RootElement.GetProperty("deck").GetProperty("pages")[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task Idle_sockets_are_closed_by_the_server()
    {
        await using var phone = await PhoneClient.ConnectAsync(DeckOrigin);
        Assert.True(await phone.WaitClosedAsync(TimeSpan.FromSeconds(6)));
    }

    [Fact]
    public async Task WebSockets_from_other_origins_are_refused()
    {
        var ex = await Assert.ThrowsAsync<WebSocketException>(() => PhoneClient.ConnectAsync(DeckOrigin, origin: "http://evil.example"));
        Assert.Contains("403", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dns_rebinding_hosts_are_refused()
    {
        using var http = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, DeckOrigin + "/");
        request.Headers.Host = $"evil.example:{_server.Options.DeckPort}";

        using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_deck_port_does_not_serve_the_editor_api()
    {
        using var http = new HttpClient();
        using var response = await http.GetAsync(DeckOrigin + "/api/status", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Ping_answers_cross_origin_for_the_local_name_check()
    {
        using var http = new HttpClient();
        using var response = await http.GetAsync(DeckOrigin + "/api/ping", TestContext.Current.CancellationToken);
        Assert.Equal("*", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    [Fact]
    public async Task The_editor_api_needs_the_token_cookie()
    {
        var editor = $"http://127.0.0.1:{_server.Options.EditorPort}";
        using var anonymous = new HttpClient();
        using var refused = await anonymous.GetAsync(editor + "/api/status", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);

        using var wrong = await anonymous.GetAsync(editor + "/editor/?t=wrong", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);

        using var handler = new HttpClientHandler { CookieContainer = new CookieContainer() };
        using var http = new HttpClient(handler);
        using var login = await http.GetAsync(_server.EditorUrl, TestContext.Current.CancellationToken);
        var status = await http.GetFromJsonAsync<JsonElement>(editor + "/api/status", TestContext.Current.CancellationToken);

        Assert.StartsWith("http://10.0.0.5:", status.GetProperty("pairing").GetProperty("url").GetString(), StringComparison.Ordinal);
        Assert.NotEmpty(status.GetProperty("pairing").GetProperty("qr").EnumerateArray());
    }

    [Fact]
    public async Task The_editor_refuses_cross_origin_writes()
    {
        var editor = $"http://127.0.0.1:{_server.Options.EditorPort}";
        using var handler = new HttpClientHandler { CookieContainer = new CookieContainer() };
        using var http = new HttpClient(handler);
        using var login = await http.GetAsync(_server.EditorUrl, TestContext.Current.CancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Post, editor + "/api/pairing/refresh");
        request.Headers.Add("Origin", "http://evil.example");

        using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task The_editor_saves_a_deck_and_rejects_an_invalid_one()
    {
        var editor = $"http://127.0.0.1:{_server.Options.EditorPort}";
        using var handler = new HttpClientHandler { CookieContainer = new CookieContainer() };
        using var http = new HttpClient(handler);
        using var login = await http.GetAsync(_server.EditorUrl, TestContext.Current.CancellationToken);

        var json = await http.GetStringAsync(editor + "/api/deck", TestContext.Current.CancellationToken);
        using var ok = await http.PutAsync(editor + "/api/deck", new StringContent(json.Replace("\"Home\"", "\"Work\"", StringComparison.Ordinal), Encoding.UTF8, "application/json"), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("Work", _server.Deck.Pages[0].Name);

        using var bad = await http.PutAsync(editor + "/api/deck", new StringContent(json.Replace("\"columns\": 3", "\"columns\": 9", StringComparison.Ordinal), Encoding.UTF8, "application/json"), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        Assert.Equal("Work", _server.Deck.Pages[0].Name);
    }

    private async Task<(string Device, string Key)> PairAsync()
    {
        await using var phone = await PhoneClient.ConnectAsync(DeckOrigin);
        await phone.SendAsync(new { t = "pair", v = 1, code = _server.Pairing.CurrentCode.Code, name = "Test phone" });
        using var paired = await phone.ReceiveAsync("paired");
        return (paired.RootElement.GetProperty("device").GetString()!, paired.RootElement.GetProperty("key").GetString()!);
    }

    private sealed class PhoneClient : IAsyncDisposable
    {
        private readonly ClientWebSocket _socket;

        private PhoneClient(ClientWebSocket socket) => _socket = socket;

        public static async Task<PhoneClient> ConnectAsync(string deckOrigin, string? origin = null)
        {
            var socket = new ClientWebSocket();
            socket.Options.SetRequestHeader("Origin", origin ?? deckOrigin);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await socket.ConnectAsync(new Uri(deckOrigin.Replace("http://", "ws://", StringComparison.Ordinal) + "/ws"), timeout.Token);
            return new PhoneClient(socket);
        }

        public Task SendAsync(object message) =>
            _socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(message), WebSocketMessageType.Text, true, CancellationToken.None);

        /// <summary>Waits for the next message of the given type, skipping others (such as state updates).</summary>
        public async Task<JsonDocument> ReceiveAsync(string type)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var buffer = new byte[64 * 1024];
            while (true)
            {
                var count = 0;
                WebSocketReceiveResult result;
                do
                {
                    result = await _socket.ReceiveAsync(new ArraySegment<byte>(buffer, count, buffer.Length - count), timeout.Token);
                    count += result.Count;
                }
                while (!result.EndOfMessage);

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    throw new InvalidOperationException($"Socket closed while waiting for '{type}'.");
                }

                var doc = JsonDocument.Parse(buffer.AsMemory(0, count));
                if (doc.RootElement.GetProperty("t").GetString() == type)
                {
                    return doc;
                }

                doc.Dispose();
            }
        }

        public async Task<bool> WaitClosedAsync(TimeSpan? within = null)
        {
            using var timeout = new CancellationTokenSource(within ?? TimeSpan.FromSeconds(5));
            var buffer = new byte[64 * 1024];
            try
            {
                while (true)
                {
                    var result = await _socket.ReceiveAsync(buffer, timeout.Token);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        return true;
                    }
                }
            }
            catch (WebSocketException)
            {
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_socket.State == WebSocketState.Open)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try
                {
                    await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", timeout.Token);
                }
                catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
                {
                    // Already gone.
                }
            }

            _socket.Dispose();
        }
    }
}
