using System.Globalization;
using Tapdeck.Core.Model;

namespace Tapdeck.Core.Actions;

/// <summary>
/// Runs what a key is set to do. The phone only ever sends a key ID; everything here comes from
/// the deck saved on the PC. Input is serialised so two macros can't interleave keystrokes.
/// </summary>
public sealed class ActionEngine : IActionRunner, IDisposable
{
    public static readonly TimeSpan DefaultScriptTimeout = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan MaxScriptTimeout = TimeSpan.FromMinutes(10);

    private readonly IInputSender _input;
    private readonly IAudioControl _audio;
    private readonly ILauncher _launcher;
    private readonly IScriptRunner _scripts;
    private readonly IObsControl _obs;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _inputGate = new(1, 1);

    public ActionEngine(IInputSender input, IAudioControl audio, ILauncher launcher, IScriptRunner scripts, IObsControl obs, TimeProvider? time = null)
    {
        _input = input;
        _audio = audio;
        _launcher = launcher;
        _scripts = scripts;
        _obs = obs;
        _time = time ?? TimeProvider.System;
    }

    public void Dispose() => _inputGate.Dispose();

    public Task<ActionResult> RunAsync(Key key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        return RunActionAsync(key.Action, cancellationToken);
    }

    public async Task<ActionResult> RunActionAsync(ActionSpec action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        switch (action.Type)
        {
            case ActionTypes.None:
            case ActionTypes.Page:
            case ActionTypes.Folder:
            case ActionTypes.Back:
                return ActionResult.Success;

            case ActionTypes.Hotkey:
                return await WithInputAsync(() => Hotkey(action), cancellationToken);

            case ActionTypes.Text:
                return string.IsNullOrEmpty(action.Text)
                    ? ActionResult.Fail("No text set.")
                    : await WithInputAsync(() => _input.TypeText(action.Text), cancellationToken);

            case ActionTypes.Media:
                return TryMedia(action.Media, out var media)
                    ? _input.SendMedia(media)
                    : ActionResult.Fail($"Unknown media key \"{action.Media}\".");

            case ActionTypes.NowPlaying:
                return _input.SendMedia(MediaKey.PlayPause);

            case ActionTypes.Audio:
                return Audio(action);

            case ActionTypes.Open:
                return string.IsNullOrWhiteSpace(action.Target)
                    ? ActionResult.Fail("Nothing to open is set.")
                    : _launcher.Open(action.Target, action.Args);

            case ActionTypes.Script:
                return await ScriptAsync(action, cancellationToken);

            case ActionTypes.Macro:
                return await MacroAsync(action, cancellationToken);

            case ActionTypes.Obs:
                return await _obs.RunAsync(action, cancellationToken);

            default:
                return ActionResult.Fail($"Unknown action \"{action.Type}\".");
        }
    }

    private ActionResult Hotkey(ActionSpec action)
    {
        if (!HotkeyParser.TryParse(action.Keys, out var hotkey, out var error))
        {
            return ActionResult.Fail(error!);
        }

        if (hotkey!.IsLockWorkstation)
        {
            return _input.LockWorkstation();
        }

        return _input.SendHotkey(hotkey);
    }

    private async Task<ActionResult> WithInputAsync(Func<ActionResult> send, CancellationToken cancellationToken)
    {
        await _inputGate.WaitAsync(cancellationToken);
        try
        {
            if (_input.CheckBlocked() is { } block)
            {
                return ActionResult.Fail(block.Reason);
            }

            return send();
        }
        finally
        {
            _inputGate.Release();
        }
    }

    private ActionResult Audio(ActionSpec action)
    {
        var device = action.Device switch
        {
            "mic" => AudioDevice.Microphone,
            "speaker" => AudioDevice.Speaker,
            _ => (AudioDevice?)null,
        };
        if (device is null)
        {
            return ActionResult.Fail("Choose the microphone or the speakers.");
        }

        var name = device == AudioDevice.Microphone ? "microphone" : "speakers";
        switch (action.Op)
        {
            case "toggle":
            case "mute":
            case "unmute":
                var current = _audio.GetMuted(device.Value);
                if (current is null)
                {
                    return ActionResult.Fail($"No {name} found.");
                }

                var target = action.Op switch
                {
                    "mute" => true,
                    "unmute" => false,
                    _ => !current.Value,
                };
                return _audio.SetMuted(device.Value, target);

            case "up":
            case "down":
            case "set":
                var volume = _audio.GetVolume(device.Value);
                if (volume is null)
                {
                    return ActionResult.Fail($"No {name} found.");
                }

                var step = Math.Clamp(action.Step ?? 5, 1, 50);
                var level = action.Op switch
                {
                    "up" => volume.Value + step,
                    "down" => volume.Value - step,
                    _ => action.Level ?? volume.Value,
                };
                return _audio.SetVolume(device.Value, Math.Clamp(level, 0, 100));

            default:
                return ActionResult.Fail($"Unknown audio action \"{action.Op}\".");
        }
    }

    private Task<ActionResult> ScriptAsync(ActionSpec action, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(action.Command))
        {
            return Task.FromResult(ActionResult.Fail("No command set."));
        }

        var shell = action.Shell is "powershell" ? "powershell" : "cmd";
        var timeout = action.TimeoutSec is > 0
            ? TimeSpan.FromSeconds(Math.Min(action.TimeoutSec.Value, MaxScriptTimeout.TotalSeconds))
            : DefaultScriptTimeout;
        return _scripts.RunAsync(new ScriptRequest(action.Command, shell, action.WorkingDir, timeout, action.Mode == "window"), cancellationToken);
    }

    private async Task<ActionResult> MacroAsync(ActionSpec action, CancellationToken cancellationToken)
    {
        if (action.Steps is null || action.Steps.Count == 0)
        {
            return ActionResult.Fail("The macro has no steps.");
        }

        for (var i = 0; i < action.Steps.Count; i++)
        {
            var step = action.Steps[i];
            if (step.DelayMs > 0)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(step.DelayMs, DeckValidator.MaxDelayMs)), _time, cancellationToken);
            }

            if (step.Action is null)
            {
                continue;
            }

            if (step.Action.Type == ActionTypes.Macro)
            {
                return ActionResult.Fail($"Step {i + 1}: a macro can't run another macro.");
            }

            var result = await RunActionAsync(step.Action, cancellationToken);
            if (!result.Ok)
            {
                return ActionResult.Fail(string.Create(CultureInfo.InvariantCulture, $"Step {i + 1}: {result.Error}"));
            }
        }

        return ActionResult.Success;
    }

    private static bool TryMedia(string? name, out MediaKey key)
    {
        switch (name)
        {
            case "playpause":
                key = MediaKey.PlayPause;
                return true;
            case "next":
                key = MediaKey.Next;
                return true;
            case "previous":
                key = MediaKey.Previous;
                return true;
            case "stop":
                key = MediaKey.Stop;
                return true;
            default:
                key = default;
                return false;
        }
    }
}
