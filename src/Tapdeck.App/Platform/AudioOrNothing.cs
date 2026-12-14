using Tapdeck.Core.Actions;

namespace Tapdeck.App.Platform;

/// <summary>Wraps Core Audio, or stands in for it when Windows audio isn't available.</summary>
public sealed class AudioOrNothing(CoreAudio? inner) : IAudioControl, IDisposable
{
    private const string Unavailable = "Windows audio isn't available on this PC.";

    public event EventHandler<AudioDevice>? Changed
    {
        add
        {
            if (inner is not null)
            {
                inner.Changed += value;
            }
        }

        remove
        {
            if (inner is not null)
            {
                inner.Changed -= value;
            }
        }
    }

    public bool? GetMuted(AudioDevice device) => inner?.GetMuted(device);

    public ActionResult SetMuted(AudioDevice device, bool muted) => inner?.SetMuted(device, muted) ?? ActionResult.Fail(Unavailable);

    public int? GetVolume(AudioDevice device) => inner?.GetVolume(device);

    public ActionResult SetVolume(AudioDevice device, int percent) => inner?.SetVolume(device, percent) ?? ActionResult.Fail(Unavailable);

    public void Dispose() => inner?.Dispose();
}
