using System.Text.Json;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// Prizes that wait on the server until the farmer next plays and claims them: the rare seeds of a season's milestone, and
/// those of the old daily leaderboard that were never fetched.
/// </summary>
public static class LeaderRewards
{
    /// <summary>Vietnam has no daylight saving time: its day is always UTC+7.</summary>
    public static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    public static DateOnly VietnamDate(DateTime utcNow) => DateOnly.FromDateTime(utcNow + VietnamOffset);

    public static async Task EnsureTables(GameDb db)
    {
        bool pg = db.Database.IsNpgsql();
        await db.Database.ExecuteSqlRawAsync(pg
            ? """CREATE TABLE IF NOT EXISTS "LeaderRewardGrants" ("Id" uuid NOT NULL PRIMARY KEY, "Day" text NOT NULL, "UserId" uuid NOT NULL REFERENCES "Users" ("Id") ON DELETE CASCADE, "Rank" integer NOT NULL, "ItemsJson" text NOT NULL, "Fairy" boolean NOT NULL, "ClaimedUtc" timestamp with time zone NULL)"""
            : """CREATE TABLE IF NOT EXISTS "LeaderRewardGrants" ("Id" TEXT NOT NULL PRIMARY KEY, "Day" TEXT NOT NULL, "UserId" TEXT NOT NULL REFERENCES "Users" ("Id") ON DELETE CASCADE, "Rank" INTEGER NOT NULL, "ItemsJson" TEXT NOT NULL, "Fairy" INTEGER NOT NULL, "ClaimedUtc" TEXT NULL)""");
        await db.Database.ExecuteSqlRawAsync(
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_LeaderRewardGrants_Day_UserId" ON "LeaderRewardGrants" ("Day", "UserId")""");
        await db.Database.ExecuteSqlRawAsync(
            """CREATE INDEX IF NOT EXISTS "IX_LeaderRewardGrants_UserId" ON "LeaderRewardGrants" ("UserId")""");
    }

    public static LeaderRewardView View(LeaderRewardGrant grant) => new(grant.Day, grant.Rank,
        JsonSerializer.Deserialize<LeaderRewardItem[]>(grant.ItemsJson) ?? [], grant.Fairy);

    public static void MapLeaderRewards(this WebApplication app)
    {
        app.MapGet("/api/game/leader-rewards", async (HttpRequest request, GameDb db) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            var pending = await db.LeaderRewardGrants.AsNoTracking()
                .Where(g => g.UserId == userId.Value && g.ClaimedUtc == null)
                .OrderBy(g => g.Day).ToListAsync();
            return Results.Ok(new LeaderRewardList(pending.Select(View).ToArray()));
        });
        app.MapPost("/api/game/leader-rewards/claim", GameStateEndpoints.ClaimLeaderRewards);
    }
}

public record LeaderRewardItem(string ItemId, int Amount);
public record LeaderRewardView(string Day, int Rank, LeaderRewardItem[] Items, bool Fairy);
public record LeaderRewardList(LeaderRewardView[] Rewards);
public record ClaimLeaderRewardsRequest(Guid RequestId);

public sealed class LeaderRewardGrant
{
    public Guid Id { get; set; }
    public string Day { get; set; } = "";
    public Guid UserId { get; set; }
    public int Rank { get; set; }
    public string ItemsJson { get; set; } = "[]";
    public bool Fairy { get; set; }
    public DateTime? ClaimedUtc { get; set; }
}

public static partial class GameStateEndpoints
{
    /// <summary>Puts every waiting prize in the bag; all of them or none if the bag is short.</summary>
    internal static async Task<IResult> ClaimLeaderRewards(HttpRequest request, ClaimLeaderRewardsRequest input,
        GameDb db, IItemCatalog catalog)
    {
        var userId = await AuthTokens.ResolveUserId(request, db);
        if (userId == null) return Results.Unauthorized();
        return await Change(request, db, input.RequestId, doc =>
        {
            var grants = db.LeaderRewardGrants.Where(g => g.UserId == doc.UserId && g.ClaimedUtc == null)
                .OrderBy(g => g.Day).ToList();
            if (grants.Count == 0) return "Không có phần thưởng nào đang chờ.";
            var trial = doc.Inventory.Select(s => new StackEntry { Slot = s.Slot, ItemId = s.ItemId, Amount = s.Amount }).ToList();
            var prizes = grants.SelectMany(g => LeaderRewards.View(g).Items).ToList();
            foreach (var prize in prizes)
            {
                if (!catalog.TryGet(prize.ItemId, out var item)) continue;
                if (!CanAdd(trial, item.Id, prize.Amount, item.MaxStack, doc.BagSize))
                    return "Túi đồ đầy, hãy dọn chỗ để nhận phần thưởng.";
                Add(trial, item.Id, prize.Amount, item.MaxStack, doc.BagSize);
            }
            foreach (var prize in prizes)
                if (catalog.TryGet(prize.ItemId, out var item))
                    Add(doc.Inventory, item.Id, prize.Amount, item.MaxStack, doc.BagSize);
            foreach (var grant in grants)
            {
                grant.ClaimedUtc = DateTime.UtcNow;
                if (grant.Fairy) doc.Progress.FairyVisitsPending++;
            }
            return null;
        });
    }

    /// <summary>FairyEvent: she flies to anything but a crop of wild seeds, which only ripens beside another; to nothing in the rain.</summary>
    internal static FarmCropState? FairyTarget(IReadOnlyList<FarmCropState> growing, bool rain, Random random)
    {
        var chosen = growing.Where(crop => crop.SeedItemId is not ("object_495" or "object_496" or "object_497" or "object_498")).ToList();
        return rain || chosen.Count == 0 ? null : chosen[random.Next(chosen.Count)];
    }

    /// <summary>
    /// The crop fairy's night visit (Farm.doFarmEvent → FairyEvent): every living crop in a 5x5 area
    /// around one growing crop becomes ready to harvest. With nothing growing, she comes another night.
    /// </summary>
    private static int FairyVisit(StateDocument doc, List<FarmCropState> crops, int day, bool won = true, bool rain = false)
    {
        // won: a visit won on the leaderboard; otherwise the random night fairy (Utility.pickFarmEvent).
        if (won && doc.Progress.FairyVisitsPending <= 0) return 0;
        // She visits the farm's fields, not the greenhouse.
        bool Growing(FarmCropState c) => !c.IsDead && c.DaysToGrow > 0 && OnStarterFarm(c.TileX, c.TileY) &&
            (c.HasHarvested ? c.RegrowDaysLeft > 0 : c.GrowthDays < c.DaysToGrow);
        var growing = crops.Where(Growing).ToList();
        // FairyEvent.setUp: she does not come on a rainy day (one won on the leaderboard does).
        if (FairyTarget(growing, !won && rain, new Random(HashCode.Combine(doc.UserId, day))) is not { } center) return 0;
        int ripened = 0;
        foreach (var crop in growing)
        {
            if (Math.Abs(crop.TileX - center.TileX) > 2 || Math.Abs(crop.TileY - center.TileY) > 2) continue;
            if (crop.HasHarvested) crop.RegrowDaysLeft = 0;
            else crop.GrowthDays = crop.DaysToGrow;
            ripened++;
        }
        if (won) doc.Progress.FairyVisitsPending--;
        doc.Progress.LastFairyVisit = new FairyVisitRecord(day, ripened, center.TileX, center.TileY);
        return ripened;
    }
}

/// <summary>The fairy's last visit: the morning it was found, how many crops she ripened and around which crop.</summary>
public record FairyVisitRecord(int Day, int Crops, int TileX = 0, int TileY = 0);
