using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Tapdeck.Core.Model;
using Tapdeck.Core.Obs;

namespace Tapdeck.Tests;

public class ObsClientTests
{
    private static ActionSpec Obs(string op, string? scene = null, string? source = null, string? mode = null) =>
        new() { Type = ActionTypes.Obs, Op = op, Scene = scene, Source = source, Mode = mode };

    private static async Task<ObsState> WaitForAsync(ObsClient client, Func<ObsState, bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            if (condition(client.State))
            {
                return client.State;
            }

            await Task.Delay(20);
        }

        throw new TimeoutException($"OBS state never matched. Last: {client.State}");
    }

    [Fact]
    public void Builds_the_authentication_string_from_the_protocol_doc_example()
    {
        // The salt and challenge from obs-websocket's protocol.md walkthrough, which uses "supersecretpassword".
        // Expected value computed separately in Python from the same documented steps.
        var auth = ObsClient.Authenticate("supersecretpassword", "lM1GncleQOaCu9lT1yeUZhFYnqhsLLP1G5lAGo3ixaI=", "+IxH4CnCiqpX1rM9scsNynZzbOe4KhDeYcTNS3PDaeY=");
        Assert.Equal("1Ct943GAT+6YQUUX47Ia/ncufilbe6+oD6lY+5kaCu4=", auth);
    }

    [Fact]
    public async Task Connects_with_a_password_and_reads_the_current_state()
    {
        await using var obs = await FakeObs.StartAsync("hunter2");
        obs.Streaming = true;
        obs.Scene = "BRB";
        await using var client = new ObsClient(NullLogger.Instance);
        client.WatchInputs(() => ["Mic/Aux"]);

        await client.ConfigureAsync(obs.Url, "hunter2");

        var state = await WaitForAsync(client, s => s.Connection == ObsConnection.Connected && s.CurrentScene is not null);
        Assert.True(state.Streaming);
        Assert.False(state.Recording);
        Assert.Equal("BRB", state.CurrentScene);
        Assert.False(state.InputMuted["Mic/Aux"]);
    }

    [Fact]
    public async Task A_wrong_password_stops_retrying_and_says_so()
    {
        await using var obs = await FakeObs.StartAsync("right");
        await using var client = new ObsClient(NullLogger.Instance);

        await client.ConfigureAsync(obs.Url, "wrong");

        var state = await WaitForAsync(client, s => s.Connection == ObsConnection.WrongPassword);
        Assert.Contains("rejected the password", state.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_password_is_explained()
    {
        await using var obs = await FakeObs.StartAsync("secret");
        await using var client = new ObsClient(NullLogger.Instance);

        await client.ConfigureAsync(obs.Url, null);

        await WaitForAsync(client, s => s.Connection == ObsConnection.NeedsPassword);
    }

    [Fact]
    public async Task Keys_explain_that_obs_is_not_running()
    {
        await using var client = new ObsClient(NullLogger.Instance);
        await client.ConfigureAsync($"ws://127.0.0.1:{Ports.Free()}", null);
        await WaitForAsync(client, s => s.Connection == ObsConnection.NotRunning);

        var result = await client.RunAsync(Obs("stream"), CancellationToken.None);

        Assert.Contains("OBS isn't running", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Switches_scenes_streams_records_and_mutes_with_live_state()
    {
        await using var obs = await FakeObs.StartAsync(null);
        await using var client = new ObsClient(NullLogger.Instance);
        await client.ConfigureAsync(obs.Url, null);
        await WaitForAsync(client, s => s.Connection == ObsConnection.Connected && s.CurrentScene == "Main");

        Assert.True((await client.RunAsync(Obs("scene", scene: "BRB"), CancellationToken.None)).Ok);
        await WaitForAsync(client, s => s.CurrentScene == "BRB");

        Assert.True((await client.RunAsync(Obs("stream"), CancellationToken.None)).Ok);
        await WaitForAsync(client, s => s.Streaming);

        Assert.True((await client.RunAsync(Obs("record"), CancellationToken.None)).Ok);
        await WaitForAsync(client, s => s.Recording);

        Assert.True((await client.RunAsync(Obs("mute", source: "Mic/Aux"), CancellationToken.None)).Ok);
        await WaitForAsync(client, s => s.InputMuted.TryGetValue("Mic/Aux", out var m) && m);
    }

    [Fact]
    public async Task Explains_obs_errors_in_plain_words()
    {
        await using var obs = await FakeObs.StartAsync(null);
        obs.Streaming = true;
        await using var client = new ObsClient(NullLogger.Instance);
        await client.ConfigureAsync(obs.Url, null);
        await WaitForAsync(client, s => s.Connection == ObsConnection.Connected);

        var missing = await client.RunAsync(Obs("scene", scene: "Gone"), CancellationToken.None);
        var already = await client.RunAsync(Obs("stream", mode: "start"), CancellationToken.None);
        var noScene = await client.RunAsync(Obs("scene"), CancellationToken.None);

        Assert.Equal("OBS has no scene or source named \"Gone\".", missing.Error);
        Assert.Equal("OBS is already streaming.", already.Error);
        Assert.Equal("Choose the OBS scene for this key.", noScene.Error);
    }

    [Fact]
    public async Task Notices_when_obs_quits_and_reconnects_when_it_returns()
    {
        var obs = await FakeObs.StartAsync(null);
        var port = obs.Port;
        await using var client = new ObsClient(NullLogger.Instance);
        await client.ConfigureAsync(obs.Url, null);
        await WaitForAsync(client, s => s.Connection == ObsConnection.Connected);

        await obs.QuitAsync();
        await obs.DisposeAsync();
        await WaitForAsync(client, s => s.Connection is ObsConnection.NotRunning or ObsConnection.Connecting);

        await using var again = await FakeObsOnPort(port);
        await WaitForAsync(client, s => s.Connection == ObsConnection.Connected);
    }

    [Fact]
    public async Task Lists_scenes_and_inputs_for_the_editor()
    {
        await using var obs = await FakeObs.StartAsync(null);
        await using var client = new ObsClient(NullLogger.Instance);
        await client.ConfigureAsync(obs.Url, null);
        await WaitForAsync(client, s => s.Connection == ObsConnection.Connected);

        Assert.Equal(["Main", "BRB", "Ending"], await client.SceneNamesAsync(CancellationToken.None));
        Assert.Equal(["Mic/Aux", "Desktop Audio"], await client.InputNamesAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Turning_obs_off_disconnects()
    {
        await using var obs = await FakeObs.StartAsync(null);
        await using var client = new ObsClient(NullLogger.Instance);
        await client.ConfigureAsync(obs.Url, null);
        await WaitForAsync(client, s => s.Connection == ObsConnection.Connected);

        await client.ConfigureAsync(null, null);

        Assert.Equal(ObsConnection.Off, client.State.Connection);
    }

    [Theory]
    [InlineData("StartRecord", 500, "OBS is already recording.")]
    [InlineData("StopStream", 501, "OBS isn't streaming.")]
    [InlineData("ToggleStream", 207, "OBS is still starting up. Try again in a moment.")]
    public void Describes_status_codes(string request, int code, string expected)
    {
        Assert.Equal(expected, ObsClient.Describe(request, new JsonObject { ["result"] = false, ["code"] = code }, null));
    }

    private static async Task<FakeObs> FakeObsOnPort(int port)
    {
        // The fake picks a free port; to restart "OBS" on the same address, retry until that port is free again.
        for (var i = 0; i < 50; i++)
        {
            var obs = await FakeObsAt(port);
            if (obs is not null)
            {
                return obs;
            }

            await Task.Delay(100);
        }

        throw new InvalidOperationException("Could not restart the fake OBS on its port.");
    }

    private static Task<FakeObs?> FakeObsAt(int port) => FakeObs.TryStartAtAsync(port);
}
