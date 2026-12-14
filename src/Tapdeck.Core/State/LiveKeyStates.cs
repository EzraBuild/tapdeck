using System.Globalization;
using Tapdeck.Core.Actions;
using Tapdeck.Core.Model;
using Tapdeck.Core.Protocol;

namespace Tapdeck.Core.State;

/// <summary>
/// Live state for audio, media and now-playing keys: mic and speaker keys light up when muted,
/// volume keys show the level, play/pause shows the right icon, now playing shows track and art.
/// Updates are coalesced, so dragging the Windows volume slider doesn't flood the phones.
/// </summary>
public sealed class LiveKeyStates : IDisposable
{
    private static readonly TimeSpan Coalesce = TimeSpan.FromMilliseconds(40);

    private readonly IAudioControl _audio;
    private readonly INowPlaying _media;
    private readonly KeyStateStore _states;
    private readonly Func<Deck> _deck;
    private readonly string _artBaseUrl;
    private readonly object _gate = new();
    private readonly Timer _timer;
    private HashSet<string> _owned = new(StringComparer.Ordinal);
    private bool _scheduled;

    public LiveKeyStates(IAudioControl audio, INowPlaying media, KeyStateStore states, Func<Deck> deck, string artBaseUrl = "/art/")
    {
        _audio = audio;
        _media = media;
        _states = states;
        _deck = deck;
        _artBaseUrl = artBaseUrl;
        _timer = new Timer(_ => RefreshNow(), null, Timeout.Infinite, Timeout.Infinite);
        _audio.Changed += OnSourceChanged;
        _media.Changed += OnSourceChanged;
    }

    /// <summary>Recompute soon. Called on audio, media and deck changes.</summary>
    public void Refresh()
    {
        lock (_gate)
        {
            if (_scheduled)
            {
                return;
            }

            _scheduled = true;
            _timer.Change(Coalesce, Timeout.InfiniteTimeSpan);
        }
    }

    public void RefreshNow()
    {
        lock (_gate)
        {
            _scheduled = false;
        }

        var keys = _deck().AllKeys().Select(x => x.Key).Where(IsLive).ToList();
        var now = new HashSet<string>(keys.Select(k => k.Id), StringComparer.Ordinal);
        HashSet<string> gone;
        lock (_gate)
        {
            gone = new HashSet<string>(_owned.Except(now), StringComparer.Ordinal);
            _owned = now;
        }

        foreach (var id in gone)
        {
            _states.Set(id, null);
        }

        var media = _media.Current;
        var micMuted = _audio.GetMuted(AudioDevice.Microphone);
        var speakerMuted = _audio.GetMuted(AudioDevice.Speaker);
        var micVolume = _audio.GetVolume(AudioDevice.Microphone);
        var speakerVolume = _audio.GetVolume(AudioDevice.Speaker);
        foreach (var key in keys)
        {
            _states.Set(key.Id, For(key.Action, micMuted, speakerMuted, micVolume, speakerVolume, media, _artBaseUrl));
        }
    }

    public void Dispose()
    {
        _audio.Changed -= OnSourceChanged;
        _media.Changed -= OnSourceChanged;
        _timer.Dispose();
    }

    public static bool IsLive(Key key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return key.Action.Type is ActionTypes.Audio or ActionTypes.NowPlaying
            || (key.Action.Type == ActionTypes.Media && key.Action.Media == "playpause");
    }

    public static KeyState? For(ActionSpec action, bool? micMuted, bool? speakerMuted, int? micVolume, int? speakerVolume, NowPlayingInfo? media, string artBaseUrl = "/art/")
    {
        ArgumentNullException.ThrowIfNull(action);
        switch (action.Type)
        {
            case ActionTypes.Audio:
                var mic = action.Device == "mic";
                var muted = mic ? micMuted : speakerMuted;
                var volume = mic ? micVolume : speakerVolume;
                if (muted is null)
                {
                    return new KeyState { Disabled = true, Reason = mic ? "No microphone found." : "No speakers found." };
                }

                return action.Op switch
                {
                    "toggle" or "mute" or "unmute" => new KeyState { On = muted },
                    "up" or "down" or "set" => new KeyState { Sub = volume is null ? null : string.Create(CultureInfo.InvariantCulture, $"{volume}%"), On = muted == true ? false : null },
                    _ => null,
                };

            case ActionTypes.Media:
                return media is null ? new KeyState() : new KeyState { Icon = media.Playing ? "builtin:pause" : "builtin:play", Label = media.Playing ? "Pause" : "Play" };

            case ActionTypes.NowPlaying:
                if (media is null)
                {
                    return new KeyState { Label = "Nothing playing", Sub = null };
                }

                return new KeyState
                {
                    Label = media.Title,
                    Sub = media.Playing ? media.Artist : media.Artist is null ? "Paused" : "Paused \u00b7 " + media.Artist,
                    Image = media.ArtFile is null ? null : artBaseUrl + media.ArtFile,
                };

            default:
                return null;
        }
    }

    private void OnSourceChanged(object? sender, EventArgs e) => Refresh();

    private void OnSourceChanged(object? sender, AudioDevice e) => Refresh();
}
