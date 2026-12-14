using Tapdeck.Core.Model;
using Tapdeck.Core.Protocol;

namespace Tapdeck.Core.Obs;

/// <summary>
/// Keeps every OBS key's live state current: greyed out with a reason when OBS can't be reached,
/// lit when its scene is on air, the stream is live, recording is on, or its source is muted.
/// </summary>
public sealed class ObsKeyStates
{
    private readonly ObsClient _obs;
    private readonly KeyStateStore _states;
    private readonly Func<Deck> _deck;
    private readonly object _gate = new();
    private HashSet<string> _owned = new(StringComparer.Ordinal);

    public ObsKeyStates(ObsClient obs, KeyStateStore states, Func<Deck> deck)
    {
        _obs = obs;
        _states = states;
        _deck = deck;
        _obs.WatchInputs(() => ObsKeys(_deck()).Where(k => k.Action.Op == "mute" && k.Action.Source is not null).Select(k => k.Action.Source!).Distinct().ToList());
        _obs.StateChanged += (_, _) => Refresh();
    }

    public static IEnumerable<Key> ObsKeys(Deck deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        return deck.AllKeys().Select(x => x.Key).Where(k => k.Action.Type == ActionTypes.Obs);
    }

    public static bool UsesObs(Deck deck) => ObsKeys(deck).Any();

    /// <summary>Recomputes all OBS keys. Call after the deck changes too.</summary>
    public void Refresh()
    {
        var state = _obs.State;
        var keys = ObsKeys(_deck()).ToList();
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

        foreach (var key in keys)
        {
            _states.Set(key.Id, For(key.Action, state));
        }
    }

    public static KeyState For(ActionSpec action, ObsState state)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(state);
        if (state.Connection != ObsConnection.Connected)
        {
            return new KeyState { Disabled = true, Reason = state.Problem };
        }

        var on = action.Op switch
        {
            "scene" => action.Scene is not null && string.Equals(action.Scene, state.CurrentScene, StringComparison.Ordinal),
            "stream" => state.Streaming,
            "record" => state.Recording,
            "mute" => action.Source is not null && state.InputMuted.TryGetValue(action.Source, out var muted) && muted,
            _ => false,
        };
        return new KeyState { On = on };
    }
}
