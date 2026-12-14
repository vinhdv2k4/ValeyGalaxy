using System.Globalization;

/// <summary>
/// The gold a farmer earned on each real (Vietnam) day, which the TV leaderboard ranks and the
/// midnight prizes pay out on. The day that just ended is kept as well, so a sale made right after
/// midnight, before that day's prizes are settled, does not wipe the score being settled.
/// Every change goes through <see cref="Add"/> and <see cref="Deduct"/> so the rollover cannot drift.
/// </summary>
public sealed class DailyEarnings
{
    public string TodayKey = "";
    public long TodayEarnings;
    public string PrevKey = "";
    public long PrevEarnings;

    public static string Key(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Today's key in Vietnam time (UTC+7).</summary>
    public static DateOnly Today() => LeaderRewards.VietnamDate(DateTime.UtcNow);

    /// <summary>Gold earned on <paramref name="day"/>; past the long range it stops growing.</summary>
    public void Add(long amount, DateOnly day)
    {
        if (amount <= 0) return;
        RollTo(day);
        TodayEarnings = Math.Min(long.MaxValue - amount, TodayEarnings) + amount;
    }

    /// <summary>Earnings undone on <paramref name="day"/> (buying one's own sale back), never below 0.</summary>
    public void Deduct(long amount, DateOnly day)
    {
        if (amount <= 0) return;
        RollTo(day);
        TodayEarnings = Math.Max(0, TodayEarnings - amount);
    }

    /// <summary>What the farmer earned on <paramref name="day"/>: today's or the day before's tally.</summary>
    public long ScoreFor(DateOnly day)
    {
        string key = Key(day);
        return TodayKey == key ? TodayEarnings : PrevKey == key ? PrevEarnings : 0;
    }

    private void RollTo(DateOnly day)
    {
        string key = Key(day);
        if (TodayKey == key) return;
        PrevKey = TodayKey;
        PrevEarnings = TodayEarnings;
        TodayKey = key;
        TodayEarnings = 0;
    }
}
