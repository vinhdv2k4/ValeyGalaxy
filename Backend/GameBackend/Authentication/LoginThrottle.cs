using System.Collections.Concurrent;

/// <summary>
/// Per-name brute-force lock: after <see cref="MaxFailures"/> wrong passwords for one login name
/// within <see cref="Window"/>, that name cannot sign in until the window has passed. It counts
/// names that do not exist too, so a locked reply says nothing about which accounts exist.
/// Kept in memory: a restart clears it, which only gives an attacker a fresh, still rate-limited try.
/// </summary>
public static class LoginThrottle
{
    public const int MaxFailures = 10;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    private const int MaxTrackedNames = 10_000;

    private sealed record Attempts(int Failures, DateTime FirstUtc);

    private static readonly ConcurrentDictionary<string, Attempts> Failures = new(StringComparer.Ordinal);

    public static bool IsLocked(string key) =>
        Failures.TryGetValue(key, out var attempts) &&
        DateTime.UtcNow - attempts.FirstUtc < Window && attempts.Failures >= MaxFailures;

    public static void Fail(string key)
    {
        var now = DateTime.UtcNow;
        if (Failures.Count >= MaxTrackedNames) Prune(now);
        Failures.AddOrUpdate(key, _ => new Attempts(1, now), (_, old) =>
            now - old.FirstUtc >= Window ? new Attempts(1, now) : old with { Failures = old.Failures + 1 });
    }

    public static void Succeed(string key) => Failures.TryRemove(key, out _);

    private static void Prune(DateTime now)
    {
        foreach (var (key, attempts) in Failures)
            if (now - attempts.FirstUtc >= Window) Failures.TryRemove(key, out _);
        // Still full of live entries (names sprayed from many addresses): forget the oldest half
        // rather than grow without bound.
        if (Failures.Count >= MaxTrackedNames)
            foreach (var key in Failures.OrderBy(pair => pair.Value.FirstUtc).Take(MaxTrackedNames / 2)
                         .Select(pair => pair.Key).ToArray())
                Failures.TryRemove(key, out _);
    }
}
