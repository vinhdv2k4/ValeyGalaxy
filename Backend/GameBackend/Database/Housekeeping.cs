using Microsoft.EntityFrameworkCore;

public static partial class GameStateEndpoints
{
    /// <summary>
    /// Rows only needed for a short time, removed when the farmer's day ends so the tables do not grow
    /// for ever (each gameplay request left a row in ProcessedGameRequests, each gathered tile one in
    /// ResourceClaims):
    /// <list type="bullet">
    /// <item>request ids older than a day: a retry comes within seconds, and the last 100 also stay in the save;</item>
    /// <item>resource claims of earlier game days: only the current day's caps read them (the old copper
    /// history check has run, and is saved, before any request reaches here);</item>
    /// <item>fishing attempts older than a day, with their treasure and double-catch rows: a cast is
    /// reeled in within minutes.</item>
    /// </list>
    /// Runs inside the day's transaction, so it is undone with it.
    /// </summary>
    private static void ForgetOldRows(GameDb db, Guid userId, int newDay)
    {
        var cutoff = DateTime.UtcNow.AddDays(-1);
        db.ProcessedGameRequests.Where(r => r.UserId == userId && r.CreatedUtc < cutoff).ExecuteDelete();
        db.MoneyEntries.Where(e => e.UserId == userId && e.GameDay < newDay - Balance.Table.LedgerDays).ExecuteDelete();
        string today = newDay.ToString(System.Globalization.CultureInfo.InvariantCulture);
        db.ResourceClaims.Where(c => c.UserId == userId && c.Day != today).ExecuteDelete();
        var oldAttempts = db.FishingAttempts.Where(a => a.UserId == userId && a.StartedUtc < cutoff);
        db.FishingTreasures.Where(t => t.UserId == userId && oldAttempts.Any(a => a.Id == t.AttemptId)).ExecuteDelete();
        db.FishingCatchBonuses.Where(b => b.UserId == userId && oldAttempts.Any(a => a.Id == b.AttemptId)).ExecuteDelete();
        oldAttempts.ExecuteDelete();
    }
}
