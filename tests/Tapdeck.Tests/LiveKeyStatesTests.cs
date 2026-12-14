using Tapdeck.Core.Actions;
using Tapdeck.Core.Model;
using Tapdeck.Core.Protocol;
using Tapdeck.Core.State;

namespace Tapdeck.Tests;

public class LiveKeyStatesTests
{
    private static ActionSpec Audio(string device, string op) => new() { Type = ActionTypes.Audio, Device = device, Op = op };

    [Fact]
    public void Mic_key_is_lit_while_muted()
    {
        Assert.Equal(true, LiveKeyStates.For(Audio("mic", "toggle"), true, false, 80, 50, null)!.On);
        Assert.Equal(false, LiveKeyStates.For(Audio("mic", "toggle"), false, false, 80, 50, null)!.On);
    }

    [Fact]
    public void Volume_keys_show_the_level()
    {
        var state = LiveKeyStates.For(Audio("speaker", "up"), false, false, 80, 37, null)!;
        Assert.Equal("37%", state.Sub);
    }

    [Fact]
    public void A_missing_microphone_greys_the_key_out()
    {
        var state = LiveKeyStates.For(Audio("mic", "toggle"), null, false, null, 50, null)!;
        Assert.True(state.Disabled);
        Assert.Equal("No microphone found.", state.Reason);
    }

    [Fact]
    public void Play_pause_shows_what_a_press_will_do()
    {
        var playing = new NowPlayingInfo("Song", "Artist", null, Playing: true, App: "Spotify");
        var key = new ActionSpec { Type = ActionTypes.Media, Media = "playpause" };
        Assert.Equal("builtin:pause", LiveKeyStates.For(key, false, false, 0, 0, playing)!.Icon);
        Assert.Equal("builtin:play", LiveKeyStates.For(key, false, false, 0, 0, playing with { Playing = false })!.Icon);
    }

    [Fact]
    public void Now_playing_shows_track_artist_and_art()
    {
        var info = new NowPlayingInfo("Teardrop", "Massive Attack", "abc.jpg", Playing: true, App: "Spotify");
        var state = LiveKeyStates.For(new ActionSpec { Type = ActionTypes.NowPlaying }, false, false, 0, 0, info)!;
        Assert.Equal("Teardrop", state.Label);
        Assert.Equal("Massive Attack", state.Sub);
        Assert.Equal("/art/abc.jpg", state.Image);

        var paused = LiveKeyStates.For(new ActionSpec { Type = ActionTypes.NowPlaying }, false, false, 0, 0, info with { Playing = false })!;
        Assert.Equal("Paused \u00b7 Massive Attack", paused.Sub);
        Assert.Equal("Nothing playing", LiveKeyStates.For(new ActionSpec { Type = ActionTypes.NowPlaying }, false, false, 0, 0, null)!.Label);
    }

    [Fact]
    public async Task Pushes_changes_into_the_key_state_store_and_cleans_up_removed_keys()
    {
        var audio = new SwitchableAudio();
        var media = new SwitchableMedia();
        var states = new KeyStateStore();
        var deck = DefaultDeck.Create();
        using var live = new LiveKeyStates(audio, media, states, () => deck);

        live.RefreshNow();
        Assert.Equal(false, states.Snapshot()["mic"].On);

        audio.Mute(true);
        await Until(() => states.Snapshot()["mic"].On == true);

        media.Set(new NowPlayingInfo("Song", null, null, true, null));
        await Until(() => states.Snapshot()["nowplaying"].Label == "Song");

        deck.Pages[0].Keys[0] = null; // the mic key is deleted
        live.RefreshNow();
        Assert.False(states.Snapshot().TryGetValue("mic", out var gone) && gone.On is not null);
    }

    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Condition never became true.");
            await Task.Delay(10);
        }
    }

    private sealed class SwitchableAudio : IAudioControl
    {
        private bool _mic;

        public event EventHandler<AudioDevice>? Changed;

        public void Mute(bool muted)
        {
            _mic = muted;
            Changed?.Invoke(this, AudioDevice.Microphone);
        }

        public bool? GetMuted(AudioDevice device) => device == AudioDevice.Microphone ? _mic : false;

        public ActionResult SetMuted(AudioDevice device, bool muted) => ActionResult.Success;

        public int? GetVolume(AudioDevice device) => 50;

        public ActionResult SetVolume(AudioDevice device, int percent) => ActionResult.Success;
    }

    private sealed class SwitchableMedia : INowPlaying
    {
        public NowPlayingInfo? Current { get; private set; }

        public event EventHandler? Changed;

        public void Set(NowPlayingInfo? info)
        {
            Current = info;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
