using Tapdeck.Core.Actions;

namespace Tapdeck.Core.State;

/// <summary>Stands in when there's no audio control: every device reads as absent.</summary>
public sealed class NoAudio : IAudioControl
{
    public event EventHandler<AudioDevice>? Changed
    {
        add { }
        remove { }
    }

    public bool? GetMuted(AudioDevice device) => null;

    public ActionResult SetMuted(AudioDevice device, bool muted) => ActionResult.Fail("Audio isn't available.");

    public int? GetVolume(AudioDevice device) => null;

    public ActionResult SetVolume(AudioDevice device, int percent) => ActionResult.Fail("Audio isn't available.");
}
