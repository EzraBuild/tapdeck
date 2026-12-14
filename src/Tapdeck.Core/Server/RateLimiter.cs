namespace Tapdeck.Core.Server;

/// <summary>Token buckets keyed by a string (an IP address or a connection).</summary>
public sealed class RateLimiter
{
    private readonly double _capacity;
    private readonly double _perSecond;
    private readonly TimeProvider _time;
    private readonly Dictionary<string, (double Tokens, long Stamp)> _buckets = new(StringComparer.Ordinal);

    public RateLimiter(double capacity, double perSecond, TimeProvider? time = null)
    {
        _capacity = capacity;
        _perSecond = perSecond;
        _time = time ?? TimeProvider.System;
    }

    public bool TryTake(string key)
    {
        lock (_buckets)
        {
            var now = _time.GetTimestamp();
            var (tokens, stamp) = _buckets.TryGetValue(key, out var b) ? b : (_capacity, now);
            var elapsed = _time.GetElapsedTime(stamp, now).TotalSeconds;
            tokens = Math.Min(_capacity, tokens + (elapsed * _perSecond));
            if (_buckets.Count > 10_000)
            {
                _buckets.Clear();
            }

            if (tokens < 1)
            {
                _buckets[key] = (tokens, now);
                return false;
            }

            _buckets[key] = (tokens - 1, now);
            return true;
        }
    }
}
