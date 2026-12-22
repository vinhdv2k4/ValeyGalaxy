using System.Text.Json;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// Real-world daily honours for the TV leaderboard: at midnight Vietnam time the ten farmers who
/// earned the most gold during the day that just ended win diamonds, the top three also win rare machines and decorations,
/// and first place also wins a visit from the crop fairy. Rewards wait on the server until the farmer next plays and claims them.
/// </summary>
public static class LeaderRewards
{
    /// <summary>Vietnam has no daylight saving time: its day is always UTC+7.</summary>
    public static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    public static DateOnly VietnamDate(DateTime utcNow) => DateOnly.FromDateTime(utcNow + VietnamOffset);

    /// <summary>The next midnight in Vietnam, as UTC.</summary>
    public static DateTime NextVietnamMidnightUtc(DateTime utcNow) =>
        VietnamDate(utcNow).AddDays(1).ToDateTime(TimeOnly.MinValue) - VietnamOffset;

    // Rarecrows and the Statue of Endless Fortune: decorations that can be put down on the farm.
    private static readonly string[] RareDecor =
    {
        "big_craftable_110", "big_craftable_113", "big_craftable_126", "big_craftable_136",
        "big_craftable_137", "big_craftable_138", "big_craftable_139", "big_craftable_140",
        "big_craftable_127"
    };

    /// <summary>Places that win a prize each real day.</summary>
    public const int RewardedPlaces = 10;

    private const string Diamond = "object_72";

    /// <summary>Diamonds for each place: 10, 7, 5 for the podium, 3 for 4th-6th, 1 for 7th-10th.</summary>
    public static int DiamondsFor(int rank) => rank switch
    {
        1 => 10, 2 => 7, 3 => 5, <= 6 => 3, <= RewardedPlaces => 1, _ => 0
    };

    /// <summary>What each place wins: diamonds for the top ten, rarer machines the higher the place.</summary>
    public static IReadOnlyList<LeaderRewardItem> PrizesFor(int rank, DateOnly day)
    {
        var prizes = new List<LeaderRewardItem> { new(Diamond, DiamondsFor(rank)) };
        if (rank <= 3) prizes.AddRange(PodiumPrizesFor(rank, day));
        return prizes;
    }

    private static IReadOnlyList<LeaderRewardItem> PodiumPrizesFor(int rank, DateOnly day)
    {
        // A different decoration each day, and a different one for each place on the same day.
        string decor = RareDecor[(day.DayNumber * 3 + rank) % RareDecor.Length];
        return rank switch
        {
            1 => new LeaderRewardItem[]
            {
                new("big_craftable_12", 1),   // Keg
                new("big_craftable_25", 1),   // Seed Maker
                new("object_645", 2),         // Iridium Sprinkler
                new(decor, 1)
            },
            2 => new LeaderRewardItem[]
            {
                new("big_craftable_15", 1),   // Preserves Jar
                new("big_craftable_10", 1),   // Bee House
                new("object_621", 2),         // Quality Sprinkler
                new(decor, 1)
            },
            _ => new LeaderRewardItem[]
            {
                new("object_621", 1),
                new(decor, 1)
            }
        };
    }

    public static async Task EnsureTables(GameDb db)
    {
        bool pg = db.Database.IsNpgsql();
        await db.Database.ExecuteSqlRawAsync(pg
            ? """CREATE TABLE IF NOT EXISTS "LeaderRewardDays" ("Day" text NOT NULL PRIMARY KEY, "SettledUtc" timestamp with time zone NOT NULL)"""
            : """CREATE TABLE IF NOT EXISTS "LeaderRewardDays" ("Day" TEXT NOT NULL PRIMARY KEY, "SettledUtc" TEXT NOT NULL)""");
        await db.Database.ExecuteSqlRawAsync(pg
            ? """CREATE TABLE IF NOT EXISTS "LeaderRewardGrants" ("Id" uuid NOT NULL PRIMARY KEY, "Day" text NOT NULL, "UserId" uuid NOT NULL REFERENCES "Users" ("Id") ON DELETE CASCADE, "Rank" integer NOT NULL, "ItemsJson" text NOT NULL, "Fairy" boolean NOT NULL, "ClaimedUtc" timestamp with time zone NULL)"""
            : """CREATE TABLE IF NOT EXISTS "LeaderRewardGrants" ("Id" TEXT NOT NULL PRIMARY KEY, "Day" TEXT NOT NULL, "UserId" TEXT NOT NULL REFERENCES "Users" ("Id") ON DELETE CASCADE, "Rank" INTEGER NOT NULL, "ItemsJson" TEXT NOT NULL, "Fairy" INTEGER NOT NULL, "ClaimedUtc" TEXT NULL)""");
        await db.Database.ExecuteSqlRawAsync(
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_LeaderRewardGrants_Day_UserId" ON "LeaderRewardGrants" ("Day", "UserId")""");
        await db.Database.ExecuteSqlRawAsync(
            """CREATE INDEX IF NOT EXISTS "IX_LeaderRewardGrants_UserId" ON "LeaderRewardGrants" ("UserId")""");
    }

    /// <summary>
    /// Awards the top ten by the gold earned on <paramref name="day"/> (called at the midnight that
    /// ends that day; a sale just after midnight moves that day's tally to the previous-day slot, which
    /// still counts). Only farmers who earned something win. Each day is settled once, even with several servers.
    /// </summary>
    public static async Task<int> Settle(GameDb db, DateOnly day)
    {
        string key = DayKey(day);
        if (await db.LeaderRewardDays.AnyAsync(d => d.Day == key)) return 0;
        var ranks = await TvEconomyEndpoints.RanksForDay(db, day);
        await using var transaction = await db.BeginGameTransactionAsync();
        db.LeaderRewardDays.Add(new LeaderRewardDay { Day = key, SettledUtc = DateTime.UtcNow });
        int granted = 0;
        foreach (var (userId, rank) in ranks)
        {
            if (rank > RewardedPlaces) continue;
            db.LeaderRewardGrants.Add(new LeaderRewardGrant
            {
                Id = Guid.NewGuid(), Day = key, UserId = userId, Rank = rank, Fairy = rank == 1,
                ItemsJson = JsonSerializer.Serialize(PrizesFor(rank, day))
            });
            granted++;
        }
        try
        {
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateException)
        {
            // Another server settled the same day first.
            db.ChangeTracker.Clear();
            return 0;
        }
        return granted;
    }

    private static string DayKey(DateOnly day) => day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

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

public sealed class LeaderRewardDay
{
    public string Day { get; set; } = "";
    public DateTime SettledUtc { get; set; }
}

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

/// <summary>Settles each day's leaderboard prizes at midnight Vietnam time.</summary>
public sealed class LeaderRewardScheduler(IServiceScopeFactory scopes, ILogger<LeaderRewardScheduler> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            // Settles the day that just ended, and catches up after the server was down at midnight.
            await SettleSafely(LeaderRewards.VietnamDate(DateTime.UtcNow).AddDays(-1));
            var wait = LeaderRewards.NextVietnamMidnightUtc(DateTime.UtcNow) - DateTime.UtcNow + TimeSpan.FromSeconds(1);
            try { await Task.Delay(wait, stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }

    private async Task SettleSafely(DateOnly day)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            int granted = await LeaderRewards.Settle(db, day);
            if (granted > 0) log.LogInformation("Leaderboard prizes for {Day}: {Count} farmers.", day, granted);
        }
        catch (Exception error)
        {
            log.LogError(error, "Could not settle leaderboard prizes for {Day}.", day);
        }
    }
}

public static partial class GameStateEndpoints
{
    /// <summary>Puts every waiting leaderboard prize in the bag; all of them or none if the bag is short.</summary>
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
                    return "Túi đồ đầy, hãy dọn chỗ để nhận quà bảng xếp hạng.";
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
        bool Growing(FarmCropState c) => !c.IsDead && c.DaysToGrow > 0 && !InGreenhouse(c.TileX, c.TileY) &&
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
