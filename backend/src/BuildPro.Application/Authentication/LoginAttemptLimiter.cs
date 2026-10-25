using System.Security.Cryptography;
using System.Text;

namespace BuildPro.Application.Authentication;

// Shared rolling windows for both routes. Never evict an active quota to admit a new key.
public sealed class LoginAttemptLimiter(SessionPolicy policy, TimeProvider clock)
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Bucket> _buckets = [];
    private int _active;

    public IDisposable Begin(string source)
    {
        lock (_gate)
        {
            Consume("ip:" + source, policy.SourceAttempts, TimeSpan.FromMinutes(1));
            if (_active >= policy.ConcurrentLogins) throw new LoginRateLimitException(1);
            _active++;
            return new Admission(this);
        }
    }

    public void Account(string canonicalEmail)
    {
        var key = "account:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalEmail)));
        lock (_gate) Consume(key, policy.AccountAttempts, TimeSpan.FromMinutes(5));
    }

    private void Consume(string key, int limit, TimeSpan window)
    {
        var now = clock.GetUtcNow();
        if (!_buckets.TryGetValue(key, out var bucket))
        {
            if (_buckets.Count >= policy.MaximumPartitions)
            {
                foreach (var expired in _buckets.Where(x => x.Value.Times.Count == 0
                    || now - x.Value.Times.Last() >= x.Value.Window).Select(x => x.Key).ToArray())
                    _buckets.Remove(expired);
                if (_buckets.Count >= policy.MaximumPartitions) throw new LoginRateLimitException(1);
            }
            _buckets[key] = bucket = new Bucket(window);
        }
        while (bucket.Times.TryPeek(out var first) && now - first >= window) bucket.Times.Dequeue();
        if (bucket.Times.Count >= limit)
            throw new LoginRateLimitException((int)Math.Ceiling((bucket.Times.Peek() + window - now).TotalSeconds));
        bucket.Times.Enqueue(now);
    }

    private sealed class Bucket(TimeSpan window)
    {
        public TimeSpan Window { get; } = window;
        public Queue<DateTimeOffset> Times { get; } = new();
    }

    private sealed class Admission(LoginAttemptLimiter owner) : IDisposable
    {
        private LoginAttemptLimiter? _owner = owner;
        public void Dispose()
        {
            var current = Interlocked.Exchange(ref _owner, null);
            if (current is not null) lock (current._gate) current._active--;
        }
    }
}
