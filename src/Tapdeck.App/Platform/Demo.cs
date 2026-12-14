using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Tapdeck.Core.Actions;
using Tapdeck.Core.State;

namespace Tapdeck.App.Platform;

/// <summary>
/// `--demo`: fixed audio and media state for screenshots and end-to-end tests, so they never show
/// (or change) what is really playing or muted on the PC running them.
/// </summary>
public sealed class DemoAudio : IAudioControl
{
    private readonly Dictionary<AudioDevice, bool> _muted = new() { [AudioDevice.Microphone] = true, [AudioDevice.Speaker] = false };
    private readonly Dictionary<AudioDevice, int> _volume = new() { [AudioDevice.Microphone] = 80, [AudioDevice.Speaker] = 40 };

    public event EventHandler<AudioDevice>? Changed;

    public bool? GetMuted(AudioDevice device) => _muted[device];

    public ActionResult SetMuted(AudioDevice device, bool muted)
    {
        _muted[device] = muted;
        Changed?.Invoke(this, device);
        return ActionResult.Success;
    }

    public int? GetVolume(AudioDevice device) => _volume[device];

    public ActionResult SetVolume(AudioDevice device, int percent)
    {
        _volume[device] = percent;
        Changed?.Invoke(this, device);
        return ActionResult.Success;
    }
}

public sealed class DemoNowPlaying : INowPlaying
{
    private DemoNowPlaying(NowPlayingInfo current) => Current = current;

    public NowPlayingInfo? Current { get; }

    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    /// <summary>A made-up track with generated cover art.</summary>
    public static DemoNowPlaying Create(string artDir)
    {
        Directory.CreateDirectory(artDir);
        const string file = "demo-cover.jpg";
        using (var bitmap = new Bitmap(256, 256))
        {
            using var g = Graphics.FromImage(bitmap);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var bg = new LinearGradientBrush(new Rectangle(0, 0, 256, 256), Color.FromArgb(24, 24, 27), Color.FromArgb(9, 9, 11), 45f);
            g.FillRectangle(bg, 0, 0, 256, 256);
            using var ring = new Pen(Color.FromArgb(198, 242, 78), 6);
            for (var i = 0; i < 4; i++)
            {
                g.DrawEllipse(ring, 48 + (i * 20), 48 + (i * 20), 160 - (i * 40), 160 - (i * 40));
            }

            bitmap.Save(Path.Combine(artDir, file), ImageFormat.Jpeg);
        }

        return new DemoNowPlaying(new NowPlayingInfo("Night Drive", "Tapdeck Demo", file, Playing: true, App: "Demo"));
    }
}
