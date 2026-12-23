/// <summary>The numbers of the day the client shows (balance.json stays the only place they are set).</summary>
public sealed record GameRules(int SecondsPerDay, int SecondsToSleep, double RestEnergyPerSecond, int RestEnergyPerDay)
{
    public static GameRules Current { get; } = new(Balance.Day.SecondsPerDay, Balance.Day.SecondsToSleep,
        Balance.Day.RestEnergyPerSecond, Balance.Day.RestEnergyPerDay);
}

/// <summary>
/// The clock of the day: real milliseconds the game has run since 6:00. It is also the ten-minute counter before the
/// day can be slept through. It only stops while the game is closed. The client runs it, and the server holds every
/// time the client claims to what can be true, so neither the clock nor the counter can be sped up or held back.
/// </summary>
internal static class DayClock
{
    /// <summary>The client saves every 30 seconds; after a longer silence the clock may have stood still.</summary>
    internal static readonly TimeSpan LongestSilence = TimeSpan.FromSeconds(45);
    /// <summary>Hitches and loading a running game may lose between two saves.</summary>
    private const long LostMs = 5_000;
    /// <summary>A first day has no night before it to count from.</summary>
    private const long FirstSaveMs = 60_000;
    /// <summary>Two requests do not take equally long to arrive. 9:59 is still refused.</summary>
    private const long SleepToleranceMs = 500;

    internal static long LengthMs => Balance.Day.SecondsPerDay * 1000L;

    /// <summary>The time the day has come to, from what the client claims.</summary>
    /// <param name="saved">The session saved last, of any day.</param>
    /// <param name="run">One start of the game: time between two starts was not played.</param>
    /// <param name="dayBegan">When the night before was settled.</param>
    internal static long Resolve(PlayerSession? saved, int gameDay, long claimedMs, Guid run, DateTime now, DateTime? dayBegan)
    {
        long claimed = Math.Clamp(claimedMs, 0, LengthMs);
        if (saved == null || saved.Day != gameDay)
            return Math.Min(claimed, dayBegan is DateTime began ? Math.Max(0, (long)(now - began).TotalMilliseconds) : FirstSaveMs);
        long reached = saved.ClockMs;
        if (saved.SavedUtc is not DateTime savedUtc || run == Guid.Empty || run != saved.Run)
            return Math.Min(reached, LengthMs);
        long gap = Math.Max(0, (long)(now - savedUtc).TotalMilliseconds);
        // At 0 the night's screens may still be up: the day starts when they are closed.
        long least = reached > 0 && gap <= LongestSilence.TotalMilliseconds ? Math.Max(reached, reached + gap - LostMs) : reached;
        return Math.Min(Math.Clamp(claimed, least, reached + gap), LengthMs);
    }

    /// <summary>Why the day cannot be slept through yet, or null.</summary>
    internal static string? SleepRefusal(long dayMs)
    {
        long needed = Balance.Day.SecondsToSleep * 1000L;
        if (dayMs + SleepToleranceMs >= needed) return null;
        long left = (needed - dayMs + 999) / 1000;
        return $"Còn {left / 60}:{left % 60:00} nữa mới ngủ qua ngày được.";
    }

    /// <summary>The time on the clock (hhmm, in steps of ten minutes).</summary>
    internal static int TimeAt(long dayMs)
    {
        int minutes = 360 + (int)(Math.Clamp(dayMs, 0, LengthMs) * 120 / LengthMs) * 10;
        return minutes / 60 * 100 + minutes % 60;
    }

    internal static long MsAt(int time)
    {
        int minutes = Math.Clamp(time / 100 * 60 + time % 100, 360, 1560) - 360;
        return (minutes * LengthMs + 1199) / 1200;
    }

    /// <summary>On everywhere but in the "Testing" environment, whose tests end days at once.</summary>
    internal static bool Enforced(IConfiguration configuration, IHostEnvironment environment) =>
        configuration.GetValue<bool?>("Game:EnforceDayClock") ?? !environment.IsEnvironment("Testing");
}
