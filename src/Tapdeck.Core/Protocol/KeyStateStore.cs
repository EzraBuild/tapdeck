namespace Tapdeck.Core.Protocol;

/// <summary>
/// Live state for every key, merged from several sources (audio, OBS, now playing, action errors).
/// Raises <see cref="Changed"/> with only the keys that changed, so phones get small updates.
/// </summary>
public sealed class KeyStateStore
{
    public static readonly TimeSpan ErrorLifetime = TimeSpan.FromSeconds(8);

    private readonly Dictionary<string, KeyState> _live = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Message, long Stamp)> _errors = new(StringComparer.Ordinal);
    private readonly TimeProvider _time;
    private readonly object _gate = new();

    public KeyStateStore(TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
    }

    public event EventHandler<IReadOnlyDictionary<string, KeyState>>? Changed;

    public IReadOnlyDictionary<string, KeyState> Snapshot()
    {
        lock (_gate)
        {
            var keys = _live.Keys.Concat(_errors.Keys).Distinct(StringComparer.Ordinal);
            return keys.ToDictionary(k => k, ComposeLocked, StringComparer.Ordinal);
        }
    }

    /// <summary>Sets the state a source computed for a key. Null removes it.</summary>
    public void Set(string keyId, KeyState? state)
    {
        ArgumentNullException.ThrowIfNull(keyId);
        Dictionary<string, KeyState> changed;
        lock (_gate)
        {
            var before = ComposeLocked(keyId);
            if (state is null)
            {
                _live.Remove(keyId);
            }
            else
            {
                _live[keyId] = state;
            }

            var after = ComposeLocked(keyId);
            if (before == after)
            {
                return;
            }

            changed = new(StringComparer.Ordinal) { [keyId] = after };
        }

        Changed?.Invoke(this, changed);
    }

    /// <summary>Shows an error on a key for a few seconds.</summary>
    public void SetError(string keyId, string message)
    {
        ArgumentNullException.ThrowIfNull(keyId);
        long stamp;
        Dictionary<string, KeyState> changed;
        lock (_gate)
        {
            stamp = _time.GetTimestamp();
            _errors[keyId] = (message, stamp);
            changed = new(StringComparer.Ordinal) { [keyId] = ComposeLocked(keyId) };
        }

        Changed?.Invoke(this, changed);
        _ = ClearLaterAsync(keyId, stamp);
    }

    public void ClearError(string keyId)
    {
        Dictionary<string, KeyState> changed;
        lock (_gate)
        {
            if (!_errors.Remove(keyId))
            {
                return;
            }

            changed = new(StringComparer.Ordinal) { [keyId] = ComposeLocked(keyId) };
        }

        Changed?.Invoke(this, changed);
    }

    private async Task ClearLaterAsync(string keyId, long stamp)
    {
        await Task.Delay(ErrorLifetime, _time).ConfigureAwait(false);
        lock (_gate)
        {
            if (!_errors.TryGetValue(keyId, out var e) || e.Stamp != stamp)
            {
                return;
            }
        }

        ClearError(keyId);
    }

    private KeyState ComposeLocked(string keyId)
    {
        var state = _live.TryGetValue(keyId, out var s) ? s : new KeyState();
        return _errors.TryGetValue(keyId, out var e) ? state with { Error = e.Message } : state;
    }
}
