using System.Collections.Concurrent;

namespace WdtechForcaVendas.Api.Security;

/// <summary>
/// Proteção contra força bruta (tentativas excessivas de login e liberação gerencial).
/// Bloqueia temporariamente após atingir o limite de falhas na janela deslizante.
/// </summary>
public sealed class LoginRateLimiter
{
    private const int MaxFailures = 5;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(5);

    private sealed class Bucket
    {
        public readonly object SyncRoot = new();
        public readonly Queue<DateTime> Failures = new();
        public DateTime? LockedUntilUtc;
    }

    private readonly ConcurrentDictionary<string, Bucket> _buckets = new(StringComparer.OrdinalIgnoreCase);

    public (bool Allowed, int RetryAfterSeconds) Check(string key)
    {
        var bucket = _buckets.GetOrAdd(key, _ => new Bucket());
        var now = DateTime.UtcNow;

        lock (bucket.SyncRoot)
        {
            if (bucket.LockedUntilUtc.HasValue && bucket.LockedUntilUtc.Value > now)
            {
                var remaining = (int)Math.Ceiling((bucket.LockedUntilUtc.Value - now).TotalSeconds);
                return (false, Math.Max(1, remaining));
            }

            Prune(bucket, now);
            return (true, 0);
        }
    }

    public (bool LockedNow, int RetryAfterSeconds) RecordFailure(string key)
    {
        var bucket = _buckets.GetOrAdd(key, _ => new Bucket());
        var now = DateTime.UtcNow;

        lock (bucket.SyncRoot)
        {
            Prune(bucket, now);
            bucket.Failures.Enqueue(now);

            if (bucket.Failures.Count >= MaxFailures)
            {
                bucket.LockedUntilUtc = now.Add(LockoutDuration);
                bucket.Failures.Clear();
                return (true, (int)LockoutDuration.TotalSeconds);
            }

            return (false, 0);
        }
    }

    public void Reset(string key)
    {
        if (_buckets.TryGetValue(key, out var bucket))
        {
            lock (bucket.SyncRoot)
            {
                bucket.Failures.Clear();
                bucket.LockedUntilUtc = null;
            }
        }
    }

    private static void Prune(Bucket bucket, DateTime now)
    {
        while (bucket.Failures.Count > 0 && now - bucket.Failures.Peek() > Window)
            bucket.Failures.Dequeue();
    }
}
