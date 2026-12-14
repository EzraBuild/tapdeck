using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Tapdeck.App.Platform;
using Tapdeck.Core.Actions;
using Tapdeck.Core.Model;
using Tapdeck.Core.Obs;
using Tapdeck.Core.Server;

namespace Tapdeck.Tests;

public class ObsKeyStatesTests
{
    private static readonly ObsState Live = new(ObsConnection.Connected, true, false, "BRB", new Dictionary<string, bool> { ["Mic/Aux"] = true });

    [Theory]
    [InlineData("scene", "BRB", null, true)]
    [InlineData("scene", "Main", null, false)]
    [InlineData("stream", null, null, true)]
    [InlineData("record", null, null, false)]
    [InlineData("mute", null, "Mic/Aux", true)]
    [InlineData("mute", null, "Desktop Audio", false)]
    public void Lights_keys_from_obs_state(string op, string? scene, string? source, bool on)
    {
        var state = ObsKeyStates.For(new ActionSpec { Type = ActionTypes.Obs, Op = op, Scene = scene, Source = source }, Live);
        Assert.Equal(on, state.On);
        Assert.Null(state.Disabled);
    }

    [Fact]
    public void Greys_out_every_obs_key_with_the_reason_when_obs_is_away()
    {
        var state = ObsKeyStates.For(new ActionSpec { Type = ActionTypes.Obs, Op = "stream" }, ObsState.Disconnected with { Connection = ObsConnection.NotRunning });
        Assert.True(state.Disabled);
        Assert.Contains("OBS isn't running", state.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Dpapi_round_trips_and_rejects_junk()
    {
        var store = new DpapiSecretStore();
        var sealed_ = store.Protect("hunter2");
        Assert.DoesNotContain("hunter2", sealed_, StringComparison.Ordinal);
        Assert.Equal("hunter2", store.Unprotect(sealed_));
        Assert.Null(store.Unprotect("bm90IHByb3RlY3RlZA=="));
        Assert.Null(store.Unprotect("not base64!"));
    }
}

/// <summary>Server, fake OBS and a phone together: OBS keys go from greyed out to lit.</summary>
public sealed class ObsServerTests : IAsyncLifetime
{
    private readonly TempDir _dir = new();
    private FakeObs _obs = null!;
    private ObsClient _client = null!;
    private TapdeckServer _server = null!;

    public async ValueTask InitializeAsync()
    {
        _obs = await FakeObs.StartAsync("pw");
        _client = new ObsClient(NullLogger.Instance);
        var options = new TapdeckServerOptions
        {
            DataDir = _dir.Path,
            DeckPort = Ports.Free(),
            EditorPort = Ports.Free(),
            DeckBindAddress = IPAddress.Loopback,
            Obs = _client,
            Secrets = new DpapiSecretStore(),
            Networks = () => [],
        };
        _server = new TapdeckServer(options, new RecordingActionRunner());
        await _server.StartAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
        await _client.DisposeAsync();
        await _obs.DisposeAsync();
        _dir.Dispose();
    }

    [Fact]
    public async Task Obs_keys_are_greyed_out_until_obs_is_set_up_then_follow_obs()
    {
        // No OBS keys yet: Tapdeck leaves OBS alone.
        Assert.Equal(ObsConnection.Off, _client.State.Connection);

        var deck = DefaultDeck.Create();
        deck.Pages[0].Keys[9] = new Key { Id = "live", Label = "Go live", Icon = "builtin:live", Action = new ActionSpec { Type = ActionTypes.Obs, Op = "stream" } };
        deck.Pages[0].Keys[10] = new Key { Id = "brb", Label = "BRB", Action = new ActionSpec { Type = ActionTypes.Obs, Op = "scene", Scene = "BRB" } };
        Assert.Empty(_server.UpdateDeck(deck));

        // Default address, no OBS there: greyed out with a reason.
        await Until(() => _server.States.Snapshot().TryGetValue("live", out var s) && s.Disabled == true);

        // The editor points Tapdeck at OBS with its password.
        var editor = $"http://127.0.0.1:{_server.Options.EditorPort}";
        using var handler = new HttpClientHandler { CookieContainer = new CookieContainer() };
        using var http = new HttpClient(handler);
        using var login = await http.GetAsync(_server.EditorUrl, TestContext.Current.CancellationToken);
        using var put = await http.PutAsJsonAsync(editor + "/api/obs", new { url = _obs.Url, password = "pw" }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        await Until(() => _client.State.Connection == ObsConnection.Connected);
        await Until(() => _server.States.Snapshot().TryGetValue("live", out var s) && s.Disabled is null && s.On == false);

        // OBS goes live elsewhere (in OBS itself): the key lights up.
        _obs.Streaming = true;
        await _obs.BroadcastAsync("StreamStateChanged", new System.Text.Json.Nodes.JsonObject { ["outputActive"] = true, ["outputState"] = "x" });
        await Until(() => _server.States.Snapshot()["live"].On == true);

        // The password is stored encrypted, never in clear.
        var settings = await File.ReadAllTextAsync(Path.Combine(_dir.Path, "settings.json"), TestContext.Current.CancellationToken);
        Assert.DoesNotContain("\"pw\"", settings, StringComparison.Ordinal);

        var view = await http.GetFromJsonAsync<JsonElement>(editor + "/api/obs", TestContext.Current.CancellationToken);
        Assert.Equal("Connected", view.GetProperty("connection").GetString());
        Assert.True(view.GetProperty("hasPassword").GetBoolean());
        var scenes = await http.GetFromJsonAsync<string[]>(editor + "/api/obs/scenes", TestContext.Current.CancellationToken);
        Assert.Equal(["Main", "BRB", "Ending"], scenes!);
    }

    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Condition never became true.");
            }

            await Task.Delay(25);
        }
    }
}
