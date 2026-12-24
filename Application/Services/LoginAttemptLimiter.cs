using System.Collections.Concurrent;

namespace Application.Services
{
    /// <summary>
    /// Slows password guessing. Counted per account, not per IP: the Blazor Server client calls the API
    /// from one address, so an IP limit would lock out every user together.
    /// </summary>
    public sealed class LoginAttemptLimiter
    {
        public const int MaxFailures = 8;
        public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);
        private const int MaxTracked = 10_000;

        private readonly ConcurrentDictionary<string, (int Failures, DateTime LastUtc)> _attempts = new();
        private readonly Func<DateTime> _utcNow;

        public LoginAttemptLimiter() : this(() => DateTime.UtcNow) { }

        public LoginAttemptLimiter(Func<DateTime> utcNow) => _utcNow = utcNow;

        private static string Key(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

        public bool IsBlocked(string? email)
            => _attempts.TryGetValue(Key(email), out var a)
               && a.Failures >= MaxFailures
               && _utcNow() - a.LastUtc < Window;

        public void RecordFailure(string? email)
        {
            var now = _utcNow();
            if (_attempts.Count >= MaxTracked)
            {
                foreach (var old in _attempts.Where(a => now - a.Value.LastUtc >= Window).ToList())
                    _attempts.TryRemove(old.Key, out _);
                if (_attempts.Count >= MaxTracked)
                    _attempts.Clear();
            }

            _attempts.AddOrUpdate(
                Key(email),
                _ => (1, now),
                (_, a) => now - a.LastUtc >= Window ? (1, now) : (a.Failures + 1, now));
        }

        public void Reset(string? email) => _attempts.TryRemove(Key(email), out _);
    }
}
