/// <summary>One reason gold came in (positive) or went out (negative) on a day.</summary>
public sealed record DaySummaryLine(string Reason, long Amount);
/// <summary>A finished day's gold, from the ledger; Money is what was left after the night was settled.</summary>
public sealed record DaySummary(int Day, long Income, long Expense, long Money, DaySummaryLine[] Lines);

public static partial class GameStateEndpoints
{
    /// <summary>Adds up the day being settled: what is saved already and what this night adds.</summary>
    private static DaySummary SummarizeDay(GameDb db, StateDocument doc, int day)
    {
        var lines = db.MoneyEntries.Where(entry => entry.UserId == doc.UserId && entry.GameDay == day)
            .Select(entry => new { entry.Reason, entry.Amount }).ToList()
            .Concat(doc.Ledger.Where(entry => entry.GameDay == day).Select(entry => new { entry.Reason, entry.Amount }))
            .GroupBy(entry => (entry.Reason, In: entry.Amount > 0))
            .Select(group => new DaySummaryLine(group.Key.Reason, group.Sum(entry => entry.Amount)))
            .OrderByDescending(line => Math.Abs(line.Amount)).ThenBy(line => line.Reason, StringComparer.Ordinal).ToArray();
        return new(day, lines.Where(line => line.Amount > 0).Sum(line => line.Amount),
            -lines.Where(line => line.Amount < 0).Sum(line => line.Amount), doc.Money, lines);
    }
}
