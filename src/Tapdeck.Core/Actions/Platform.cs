namespace Tapdeck.Core.Actions;

public enum MediaKey
{
    PlayPause,
    Next,
    Previous,
    Stop,
}

public enum AudioDevice
{
    /// <summary>Every active microphone: "system-wide mic mute".</summary>
    Microphone,

    /// <summary>The default speakers or headphones.</summary>
    Speaker,
}

/// <summary>Why input can't be sent right now, or null when it can.</summary>
public sealed record InputBlock(string Reason);

/// <summary>Keyboard input. On Windows this is SendInput.</summary>
public interface IInputSender
{
    /// <summary>Returns a reason when Windows would silently drop the input (an app running as administrator).</summary>
    InputBlock? CheckBlocked();

    ActionResult SendHotkey(Hotkey hotkey);

    ActionResult TypeText(string text);

    ActionResult SendMedia(MediaKey key);

    ActionResult LockWorkstation();
}

/// <summary>System audio: mute and volume for microphones and speakers.</summary>
public interface IAudioControl
{
    /// <summary>Mute state, or null when there is no such device.</summary>
    bool? GetMuted(AudioDevice device);

    ActionResult SetMuted(AudioDevice device, bool muted);

    /// <summary>Volume 0 to 100, or null when there is no such device.</summary>
    int? GetVolume(AudioDevice device);

    ActionResult SetVolume(AudioDevice device, int percent);

    /// <summary>Raised when mute or volume changes, from Tapdeck or anywhere else.</summary>
    event EventHandler<AudioDevice>? Changed;
}

/// <summary>Opens apps, files, folders and URLs.</summary>
public interface ILauncher
{
    ActionResult Open(string target, string? args);
}

public sealed record ScriptRequest(string Command, string Shell, string? WorkingDir, TimeSpan Timeout, bool ShowWindow);

/// <summary>Runs commands defined on the PC.</summary>
public interface IScriptRunner
{
    Task<ActionResult> RunAsync(ScriptRequest request, CancellationToken cancellationToken);
}

/// <summary>OBS Studio over obs-websocket. Implemented in issue #7.</summary>
public interface IObsControl
{
    Task<ActionResult> RunAsync(Model.ActionSpec action, CancellationToken cancellationToken);
}

/// <summary>Used until OBS support is wired in.</summary>
public sealed class NoObs : IObsControl
{
    public Task<ActionResult> RunAsync(Model.ActionSpec action, CancellationToken cancellationToken) =>
        Task.FromResult(ActionResult.Fail("OBS isn't connected. Set it up in Tapdeck on the PC."));
}
