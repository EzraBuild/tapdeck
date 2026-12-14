using Tapdeck.Core.Actions;
using Tapdeck.Core.Model;

namespace Tapdeck.Tests;

public class ActionEngineTests
{
    private readonly FakeInput _input = new();
    private readonly FakeAudio _audio = new();
    private readonly FakeLauncher _launcher = new();
    private readonly FakeScripts _scripts = new();

    private ActionEngine Engine() => new(_input, _audio, _launcher, _scripts, new NoObs());

    private static Key K(ActionSpec action) => new() { Id = "k", Label = "Key", Action = action };

    [Fact]
    public async Task Sends_a_parsed_hotkey()
    {
        using var engine = Engine();
        var result = await engine.RunAsync(K(new ActionSpec { Type = ActionTypes.Hotkey, Keys = "ctrl+shift+m" }), CancellationToken.None);
        Assert.True(result.Ok);
        Assert.Equal(["hotkey Ctrl+Shift+M"], _input.Log);
    }

    [Fact]
    public async Task Win_L_locks_the_pc_instead_of_sending_keys()
    {
        using var engine = Engine();
        await engine.RunAsync(K(new ActionSpec { Type = ActionTypes.Hotkey, Keys = "win+l" }), CancellationToken.None);
        Assert.Equal(["lock"], _input.Log);
    }

    [Fact]
    public async Task Refuses_input_when_an_admin_window_has_focus()
    {
        _input.Block = new InputBlock("Task Manager runs as administrator.");
        using var engine = Engine();

        var hotkey = await engine.RunAsync(K(new ActionSpec { Type = ActionTypes.Hotkey, Keys = "ctrl+c" }), CancellationToken.None);
        var text = await engine.RunAsync(K(new ActionSpec { Type = ActionTypes.Text, Text = "hi" }), CancellationToken.None);

        Assert.Equal("Task Manager runs as administrator.", hotkey.Error);
        Assert.False(text.Ok);
        Assert.Empty(_input.Log);
    }

    [Fact]
    public async Task Bad_hotkeys_are_explained()
    {
        using var engine = Engine();
        var result = await engine.RunAsync(K(new ActionSpec { Type = ActionTypes.Hotkey, Keys = "ctrl+banana" }), CancellationToken.None);
        Assert.Equal("Unknown key \"banana\".", result.Error);
    }

    [Fact]
    public async Task Types_text_and_sends_media_keys()
    {
        using var engine = Engine();
        await engine.RunAsync(K(new ActionSpec { Type = ActionTypes.Text, Text = "Hello" }), CancellationToken.None);
        await engine.RunAsync(K(new ActionSpec { Type = ActionTypes.Media, Media = "next" }), CancellationToken.None);
        await engine.RunAsync(K(new ActionSpec { Type = ActionTypes.NowPlaying }), CancellationToken.None);
        Assert.Equal(["text Hello", "media Next", "media PlayPause"], _input.Log);
    }

    [Fact]
    public async Task Mic_toggle_mutes_then_unmutes()
    {
        using var engine = Engine();
        var toggle = K(new ActionSpec { Type = ActionTypes.Audio, Device = "mic", Op = "toggle" });

        await engine.RunAsync(toggle, CancellationToken.None);
        Assert.True(_audio.Muted[AudioDevice.Microphone]);
        await engine.RunAsync(toggle, CancellationToken.None);
        Assert.False(_audio.Muted[AudioDevice.Microphone]);
    }

    [Fact]
    public async Task Volume_steps_are_clamped_to_0_and_100()
    {
        _audio.Volume[AudioDevice.Speaker] = 97;
        using var engine = Engine();
        await engine.RunAsync(K(new ActionSpec { Type = ActionTypes.Audio, Device = "speaker", Op = "up", Step = 5 }), CancellationToken.None);
        Assert.Equal(100, _audio.Volume[AudioDevice.Speaker]);

        await engine.RunAsync(K(new ActionSpec { Type = ActionTypes.Audio, Device = "speaker", Op = "set", Level = -20 }), CancellationToken.None);
        Assert.Equal(0, _audio.Volume[AudioDevice.Speaker]);
    }

    [Fact]
    public async Task Missing_audio_devices_are_reported()
    {
        _audio.Present = false;
        using var engine = Engine();
        var result = await engine.RunAsync(K(new ActionSpec { Type = ActionTypes.Audio, Device = "mic", Op = "toggle" }), CancellationToken.None);
        Assert.Equal("No microphone found.", result.Error);
    }

    [Fact]
    public async Task Opens_targets_and_runs_scripts_with_defaults()
    {
        using var engine = Engine();
        await engine.RunAsync(K(new ActionSpec { Type = ActionTypes.Open, Target = "https://example.com" }), CancellationToken.None);
        await engine.RunAsync(K(new ActionSpec { Type = ActionTypes.Script, Command = "git pull", WorkingDir = @"C:\repo" }), CancellationToken.None);
        await engine.RunAsync(K(new ActionSpec { Type = ActionTypes.Script, Command = "npm test", Shell = "powershell", TimeoutSec = 99999, Mode = "window" }), CancellationToken.None);

        Assert.Equal(["https://example.com"], _launcher.Opened);
        Assert.Equal(new ScriptRequest("git pull", "cmd", @"C:\repo", ActionEngine.DefaultScriptTimeout, false), _scripts.Requests[0]);
        Assert.Equal(ActionEngine.MaxScriptTimeout, _scripts.Requests[1].Timeout);
        Assert.True(_scripts.Requests[1].ShowWindow);
        Assert.Equal("powershell", _scripts.Requests[1].Shell);
    }

    [Fact]
    public async Task Macros_run_steps_in_order_with_delays()
    {
        using var engine = Engine();
        var macro = K(new ActionSpec
        {
            Type = ActionTypes.Macro,
            Steps =
            [
                new MacroStep { Action = new ActionSpec { Type = ActionTypes.Hotkey, Keys = "ctrl+c" } },
                new MacroStep { DelayMs = 30, Action = new ActionSpec { Type = ActionTypes.Text, Text = "x" } },
                new MacroStep { Action = new ActionSpec { Type = ActionTypes.Media, Media = "playpause" } },
            ],
        });

        var started = DateTime.UtcNow;
        var result = await engine.RunAsync(macro, CancellationToken.None);

        Assert.True(result.Ok);
        Assert.Equal(["hotkey Ctrl+C", "text x", "media PlayPause"], _input.Log);
        Assert.True(DateTime.UtcNow - started >= TimeSpan.FromMilliseconds(25));
    }

    [Fact]
    public async Task A_failing_macro_step_stops_the_macro_and_says_which()
    {
        using var engine = Engine();
        var macro = K(new ActionSpec
        {
            Type = ActionTypes.Macro,
            Steps =
            [
                new MacroStep { Action = new ActionSpec { Type = ActionTypes.Text, Text = "a" } },
                new MacroStep { Action = new ActionSpec { Type = ActionTypes.Hotkey, Keys = "nope+x" } },
                new MacroStep { Action = new ActionSpec { Type = ActionTypes.Text, Text = "never" } },
            ],
        });

        var result = await engine.RunAsync(macro, CancellationToken.None);

        Assert.Equal("Step 2: Unknown key \"nope\".", result.Error);
        Assert.Equal(["text a"], _input.Log);
    }

    [Fact]
    public async Task Navigation_and_empty_keys_do_nothing_on_the_pc()
    {
        using var engine = Engine();
        Assert.True((await engine.RunAsync(K(new ActionSpec { Type = ActionTypes.Page, PageId = "x" }), CancellationToken.None)).Ok);
        Assert.True((await engine.RunAsync(K(new ActionSpec { Type = ActionTypes.None }), CancellationToken.None)).Ok);
        Assert.Empty(_input.Log);
    }

    [Fact]
    public async Task Obs_keys_explain_when_obs_is_not_connected()
    {
        using var engine = Engine();
        var result = await engine.RunAsync(K(new ActionSpec { Type = ActionTypes.Obs, Op = "stream", Mode = "toggle" }), CancellationToken.None);
        Assert.Contains("OBS", result.Error, StringComparison.Ordinal);
    }

    private sealed class FakeInput : IInputSender
    {
        public List<string> Log { get; } = [];

        public InputBlock? Block { get; set; }

        public InputBlock? CheckBlocked() => Block;

        public ActionResult SendHotkey(Hotkey hotkey)
        {
            Log.Add("hotkey " + hotkey.Display);
            return ActionResult.Success;
        }

        public ActionResult TypeText(string text)
        {
            Log.Add("text " + text);
            return ActionResult.Success;
        }

        public ActionResult SendMedia(MediaKey key)
        {
            Log.Add("media " + key);
            return ActionResult.Success;
        }

        public ActionResult LockWorkstation()
        {
            Log.Add("lock");
            return ActionResult.Success;
        }
    }

    private sealed class FakeAudio : IAudioControl
    {
        public bool Present { get; set; } = true;

        public Dictionary<AudioDevice, bool> Muted { get; } = new() { [AudioDevice.Microphone] = false, [AudioDevice.Speaker] = false };

        public Dictionary<AudioDevice, int> Volume { get; } = new() { [AudioDevice.Microphone] = 80, [AudioDevice.Speaker] = 50 };

        public event EventHandler<AudioDevice>? Changed;

        public bool? GetMuted(AudioDevice device) => Present ? Muted[device] : null;

        public ActionResult SetMuted(AudioDevice device, bool muted)
        {
            Muted[device] = muted;
            Changed?.Invoke(this, device);
            return ActionResult.Success;
        }

        public int? GetVolume(AudioDevice device) => Present ? Volume[device] : null;

        public ActionResult SetVolume(AudioDevice device, int percent)
        {
            Volume[device] = percent;
            return ActionResult.Success;
        }
    }

    private sealed class FakeLauncher : ILauncher
    {
        public List<string> Opened { get; } = [];

        public ActionResult Open(string target, string? args)
        {
            Opened.Add(target);
            return ActionResult.Success;
        }
    }

    private sealed class FakeScripts : IScriptRunner
    {
        public List<ScriptRequest> Requests { get; } = [];

        public Task<ActionResult> RunAsync(ScriptRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(ActionResult.Success);
        }
    }
}
