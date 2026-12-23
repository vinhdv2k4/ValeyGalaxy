using Microsoft.EntityFrameworkCore;

/// <summary>One farmer's finished season: what it earned, the milestone reached and, once settled, the place on its board.</summary>
public sealed class SeasonResult
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public int Year { get; set; }
    /// <summary>0 spring to 3 winter.</summary>
    public int Season { get; set; }
    /// <summary>1 to 3 by the farm's year; 0 for an admin account, which is never ranked.</summary>
    public int League { get; set; }
    public long Revenue { get; set; }
    /// <summary>0 none, 1 bronze to 4 diamond.</summary>
    public int Tier { get; set; }
    public DateTime FinishedUtc { get; set; }
    /// <summary>The end of the period it was ranked in; null while that period is still open.</summary>
    public DateTime? SettledUtc { get; set; }
    /// <summary>0 when not ranked (nothing earned).</summary>
    public int Rank { get; set; }
    /// <summary>Percent off one rent payment, won with the place.</summary>
    public int RentDiscount { get; set; }
    public DateTime? DiscountUsedUtc { get; set; }
}

/// <param name="Tiers">Revenue for bronze, silver, gold and diamond in the first league, spring to winter.</param>
/// <param name="LeagueMultipliers">What the tiers are multiplied by in each league.</param>
/// <param name="RewardPercent">Gold given at once: this percent of the highest milestone reached.</param>
/// <param name="RareSeeds">Rare seeds for each milestone.</param>
/// <param name="SeedOfSeason">The seed given at the end of each season, spring to winter.</param>
/// <param name="RentDiscounts">Percent off one rent payment for the first places.</param>
/// <param name="FullBoard">With fewer ranked farmers than this only first place is rewarded.</param>
/// <param name="SettleHours">Hours of the day in Vietnam when finished seasons are ranked.</param>
/// <param name="Titles">Name-tag titles of a diamond season, spring to winter.</param>
public sealed record RankingBalance(long[][] Tiers, int[] LeagueMultipliers, int RewardPercent, int[] RareSeeds,
    string[] SeedOfSeason, int[] RentDiscounts, int FullBoard, int[] SettleHours, string[] Titles)
{
    internal bool IsValid =>
        Tiers is { Length: 4 } && Tiers.All(row => row is { Length: SeasonRanking.TierCount } && row[0] > 0 && row.Zip(row.Skip(1)).All(p => p.First < p.Second)) &&
        LeagueMultipliers is { Length: > 0 } && LeagueMultipliers.All(value => value > 0) &&
        RewardPercent is >= 0 and <= 100 && RareSeeds is { Length: SeasonRanking.TierCount } && RareSeeds.All(value => value >= 0) &&
        SeedOfSeason is { Length: 4 } && Titles is { Length: 4 } &&
        RentDiscounts is not null && RentDiscounts.All(value => value is >= 0 and <= 100) && FullBoard >= 1 &&
        SettleHours is { Length: > 0 } && SettleHours.All(hour => hour is >= 0 and < 24);
}

public record SeasonBoardEntry(int Rank, string FarmerName, string FarmName, int Year, long Revenue, int Tier, bool You);
/// <summary>The farmer's own season in progress. NextAt is the next milestone's revenue (0 past the last).</summary>
public record SeasonStanding(int Season, int Year, int League, long Revenue, int Tier, long NextAt, int RentDiscount);
/// <summary>View: "open" (finished in the period still open, places may change), "last" (the period settled last) or "best" (all time).</summary>
public record SeasonBoardResponse(int Season, int League, string View, int Entrants, double SecondsToSettle, int FullBoard,
    long[] Tiers, int[] RentDiscounts, SeasonBoardEntry[] Entries, SeasonStanding Mine);
/// <summary>What a farmer's name tag shows: a rewarded place in their last ranked season, and the title of a diamond season.</summary>
public sealed record NameHonour(int Rank, string Title);

/// <summary>
/// The season boards. A farm's own crops and animal products sold during a season make its revenue; on the night of day
/// 28 it is written down and starts again from 0. Farmers finish seasons at different real times, so three times a day
/// (Vietnam time) those who finished since the last time are ranked against each other, by season and league.
/// </summary>
public static class SeasonRanking
{
    internal const int TierCount = 4;
    internal const int DaysPerSeason = 28;
    private const int BoardRows = 10;
    internal static readonly string[] SeasonNames = ["Xuân", "Hạ", "Thu", "Đông"];
    internal static readonly string[] LeagueNames = ["Tân Binh", "Chủ Trại", "Đại Điền Chủ"];
    internal static readonly string[] TierNames = ["", "Đồng", "Bạc", "Vàng", "Kim Cương"];

    internal static RankingBalance Rules => Balance.Table.Ranking;

    /// <summary>Counts seasons from the farm's first day: 0 is the first spring.</summary>
    internal static int SeasonIndex(int day) => (Math.Max(1, day) - 1) / DaysPerSeason;
    internal static int YearOf(int seasonIndex) => seasonIndex / 4 + 1;
    internal static int LeagueOf(int year) => Math.Clamp(year, 1, Rules.LeagueMultipliers.Length);
    internal static long[] TiersOf(int season, int league) =>
        Rules.Tiers[season].Select(value => value * Rules.LeagueMultipliers[Math.Clamp(league, 1, Rules.LeagueMultipliers.Length) - 1]).ToArray();
    internal static int TierFor(long revenue, int season, int league) => TiersOf(season, league).Count(value => revenue >= value);

    /// <summary>When a season finished at <paramref name="utc"/> is ranked.</summary>
    internal static DateTime PeriodEnd(DateTime utc)
    {
        var local = utc + LeaderRewards.VietnamOffset;
        return Enumerable.Range(0, 2).SelectMany(day => Rules.SettleHours.Order().Select(hour => local.Date.AddDays(day).AddHours(hour)))
            .First(time => time > local) - LeaderRewards.VietnamOffset;
    }

    public static async Task EnsureTable(GameDb db)
    {
        await db.Database.ExecuteSqlRawAsync(db.Database.IsNpgsql()
            ? """CREATE TABLE IF NOT EXISTS "SeasonResults" ("Id" uuid NOT NULL PRIMARY KEY, "UserId" uuid NOT NULL REFERENCES "Users" ("Id") ON DELETE CASCADE, "Year" integer NOT NULL, "Season" integer NOT NULL, "League" integer NOT NULL, "Revenue" bigint NOT NULL, "Tier" integer NOT NULL, "FinishedUtc" timestamp with time zone NOT NULL, "SettledUtc" timestamp with time zone NULL, "Rank" integer NOT NULL, "RentDiscount" integer NOT NULL, "DiscountUsedUtc" timestamp with time zone NULL)"""
            : """CREATE TABLE IF NOT EXISTS "SeasonResults" ("Id" TEXT NOT NULL PRIMARY KEY, "UserId" TEXT NOT NULL REFERENCES "Users" ("Id") ON DELETE CASCADE, "Year" INTEGER NOT NULL, "Season" INTEGER NOT NULL, "League" INTEGER NOT NULL, "Revenue" INTEGER NOT NULL, "Tier" INTEGER NOT NULL, "FinishedUtc" TEXT NOT NULL, "SettledUtc" TEXT NULL, "Rank" INTEGER NOT NULL, "RentDiscount" INTEGER NOT NULL, "DiscountUsedUtc" TEXT NULL)""");
        // A season is written down once, however often its last night is replayed.
        await db.Database.ExecuteSqlRawAsync(
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_SeasonResults_UserId_Year_Season" ON "SeasonResults" ("UserId", "Year", "Season")""");
        await db.Database.ExecuteSqlRawAsync(
            """CREATE INDEX IF NOT EXISTS "IX_SeasonResults_League_Season_SettledUtc" ON "SeasonResults" ("League", "Season", "SettledUtc")""");
    }

    /// <summary>
    /// Ranks every season finished in a period that has ended. Periods missed while the server was down are ranked one by
    /// one, as they would have been. Each result is ranked once, even with several servers.
    /// </summary>
    public static async Task<int> Settle(GameDb db, DateTime now)
    {
        await using var transaction = await db.BeginGameTransactionAsync();
        var waiting = await db.SeasonResults.Where(result => result.SettledUtc == null).ToListAsync();
        int settled = 0;
        foreach (var board in waiting.GroupBy(result => (Period: PeriodEnd(result.FinishedUtc), result.League, result.Season)))
        {
            if (board.Key.Period > now) continue;
            Rank(board);
            int entrants = board.Count(result => result.Rank > 0);
            foreach (var result in board)
            {
                if (await db.SeasonResults.Where(row => row.Id == result.Id && row.SettledUtc == null).ExecuteUpdateAsync(setters => setters
                        .SetProperty(row => row.SettledUtc, board.Key.Period).SetProperty(row => row.Rank, result.Rank)
                        .SetProperty(row => row.RentDiscount, result.RentDiscount)) != 1)
                    return 0; // Another server is ranking the same period: nothing of this one is kept.
                if (result.Rank > 0) PlayerNotices.Add(db, result.UserId, ResultLetter(result, entrants));
                settled++;
            }
        }
        // The rows were written above; only the letters are left to save.
        foreach (var result in waiting) db.Entry(result).State = EntityState.Detached;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        if (settled > 0) HonourCaches.TryRemove(CacheKey(db), out _);
        return settled;
    }

    /// <summary>Places by revenue; equal revenue shares a place (1, 1, 3). Nothing earned takes no place.</summary>
    internal static void Rank(IEnumerable<SeasonResult> board)
    {
        var ranked = board.Where(result => result.Revenue > 0).OrderByDescending(result => result.Revenue).ThenBy(result => result.FinishedUtc).ToList();
        for (int i = 0; i < ranked.Count; i++)
        {
            var result = ranked[i];
            result.Rank = i > 0 && ranked[i - 1].Revenue == result.Revenue ? ranked[i - 1].Rank : i + 1;
            bool rewarded = result.Rank <= Rules.RentDiscounts.Length && (result.Rank == 1 || ranked.Count >= Rules.FullBoard);
            result.RentDiscount = rewarded ? Rules.RentDiscounts[result.Rank - 1] : 0;
        }
    }

    private static string ResultLetter(SeasonResult result, int entrants) =>
        $"Bảng xếp hạng mùa {SeasonNames[result.Season]}, giải {LeagueNames[result.League - 1]}^^" +
        $"Với doanh thu {result.Revenue:N0}g, nông trại của bạn đứng hạng {result.Rank} trong {entrants} nông trại vừa hết mùa.^^" +
        (result.RentDiscount > 0 ? $"Phần thưởng: giảm {result.RentDiscount}% tiền thuê nông trại chính ở lần đóng tới (dùng một lần, không cộng dồn).^^" : "") +
        "Ban tổ chức Bảng xếp hạng";

    internal static async Task<SeasonBoardResponse> Board(GameDb db, Guid userId, int? season, int? league, string? view)
    {
        var mine = await GameStateEndpoints.Standing(db, userId);
        int shownSeason = season is >= 0 and < 4 ? season.Value : mine.Season;
        int shownLeague = league is >= 1 && league <= Rules.LeagueMultipliers.Length ? league.Value : mine.League;
        string shownView = view is "last" or "best" ? view : "open";
        var results = db.SeasonResults.AsNoTracking()
            .Where(result => result.League == shownLeague && result.Season == shownSeason && result.Revenue > 0);
        if (shownView == "open") results = results.Where(result => result.SettledUtc == null);
        else if (shownView == "last")
        {
            var latest = await results.MaxAsync(result => result.SettledUtc);
            results = results.Where(result => result.SettledUtc != null && result.SettledUtc == latest);
        }
        int entrants = await results.CountAsync();
        var rows = await (from result in results
                          join farmer in db.Farmers.AsNoTracking() on result.UserId equals farmer.UserId
                          orderby result.Revenue descending, result.FinishedUtc
                          select new { result.UserId, result.Year, result.Revenue, result.Tier, farmer.Name, farmer.FarmName }).Take(BoardRows).ToListAsync();
        var entries = new List<SeasonBoardEntry>(rows.Count);
        foreach (var row in rows)
            // Never expose the login username.
            entries.Add(new SeasonBoardEntry(entries.Count > 0 && entries[^1].Revenue == row.Revenue ? entries[^1].Rank : entries.Count + 1,
                string.IsNullOrWhiteSpace(row.Name) ? FarmerNames.Fallback : row.Name, row.FarmName ?? "", row.Year, row.Revenue, row.Tier, row.UserId == userId));
        var now = DateTime.UtcNow;
        return new(shownSeason, shownLeague, shownView, entrants, (PeriodEnd(now) - now).TotalSeconds, Rules.FullBoard,
            TiersOf(shownSeason, shownLeague), Rules.RentDiscounts, entries.ToArray(), mine);
    }

    // ── Name tags ────────────────────────────────────────────────────────────────────────────

    private sealed record HonourCache(DateTime LoadedUtc, IReadOnlyDictionary<Guid, NameHonour> Honours);
    private static readonly TimeSpan HonourCacheLifetime = TimeSpan.FromSeconds(10);
    // Keyed by database so separate test hosts in one process never share a ranking.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, HonourCache> HonourCaches = new(StringComparer.Ordinal);
    private static string CacheKey(GameDb db) => db.Database.GetConnectionString() ?? "";

    /// <summary>World presence asks ten times a second per player, so the honours are re-read at most every few seconds.</summary>
    internal static async Task<IReadOnlyDictionary<Guid, NameHonour>> Honours(GameDb db)
    {
        if (HonourCaches.TryGetValue(CacheKey(db), out var cached) && DateTime.UtcNow - cached.LoadedUtc < HonourCacheLifetime)
            return cached.Honours;
        // A place is worn until the farmer's next season is ranked, for a month at most.
        var since = DateTime.UtcNow.AddDays(-30);
        var ranked = await db.SeasonResults.AsNoTracking().Where(result => result.SettledUtc != null && result.SettledUtc > since)
            .Select(result => new { result.UserId, result.FinishedUtc, result.Rank, result.RentDiscount }).ToListAsync();
        var diamonds = await db.SeasonResults.AsNoTracking().Where(result => result.Tier == TierCount)
            .Select(result => new { result.UserId, result.FinishedUtc, result.Season }).ToListAsync();
        var ranks = ranked.GroupBy(result => result.UserId).Select(group => group.MaxBy(result => result.FinishedUtc)!)
            .Where(result => result.RentDiscount > 0).ToDictionary(result => result.UserId, result => result.Rank);
        var titles = diamonds.GroupBy(result => result.UserId)
            .ToDictionary(group => group.Key, group => Rules.Titles[group.MaxBy(result => result.FinishedUtc)!.Season]);
        var honours = ranks.Keys.Union(titles.Keys)
            .ToDictionary(id => id, id => new NameHonour(ranks.GetValueOrDefault(id), titles.GetValueOrDefault(id, "")));
        HonourCaches[CacheKey(db)] = new HonourCache(DateTime.UtcNow, honours);
        return honours;
    }
}

/// <summary>Ranks the finished seasons at each settling hour, and once at the start for those missed while down.</summary>
public sealed class SeasonRankingClock(IServiceScopeFactory scopes, ILogger<SeasonRankingClock> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                int settled = await SeasonRanking.Settle(scope.ServiceProvider.GetRequiredService<GameDb>(), DateTime.UtcNow);
                if (settled > 0) log.LogInformation("Season boards: {Count} results ranked.", settled);
            }
            catch (Exception error) { log.LogError(error, "Could not rank the finished seasons."); }
            // At the hour itself; a failed try is made again within minutes.
            var wait = SeasonRanking.PeriodEnd(DateTime.UtcNow) - DateTime.UtcNow + TimeSpan.FromSeconds(1);
            if (wait > TimeSpan.FromMinutes(5)) wait = TimeSpan.FromMinutes(5);
            try { await Task.Delay(wait, stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}

public static partial class GameStateEndpoints
{
    /// <summary>
    /// Counts crops, fruit and animal products taken on the farm. Only as many of a good as were counted here can later
    /// count as revenue, so what was bought or given sells as always but adds nothing to the season.
    /// </summary>
    private static void CountHomeGrown(StateDocument doc, string? itemId, int amount)
    {
        if (itemId == null || amount == 0 || MarketGood(doc, itemId) is not { } good) return;
        int count = doc.Progress.HomeGrown.GetValueOrDefault(good.Index) + amount;
        if (count > 0) doc.Progress.HomeGrown[good.Index] = count;
        else doc.Progress.HomeGrown.Remove(good.Index);
    }

    /// <summary>Goods sold: what the farm grew itself goes to the season's revenue. Returns how many of them it was.</summary>
    private static int CountSeasonSale(StateDocument doc, string itemId, int amount, int unitPrice)
    {
        if (MarketGood(doc, itemId) is not { } good) return 0;
        int own = Math.Min(amount, doc.Progress.HomeGrown.GetValueOrDefault(good.Index));
        if (own <= 0) return 0;
        CountHomeGrown(doc, itemId, -own);
        AddSeasonRevenue(doc, (long)own * unitPrice);
        return own;
    }

    private static void AddSeasonRevenue(StateDocument doc, long amount)
    {
        int season = SeasonRanking.SeasonIndex(doc.GameDay);
        // An admin's jump to another day must not carry a season's revenue along.
        if (doc.Progress.RevenueSeason != season) (doc.Progress.RevenueSeason, doc.Progress.SeasonRevenue) = (season, 0);
        doc.Progress.SeasonRevenue = Math.Clamp(doc.Progress.SeasonRevenue + amount, 0, MoneyLimit);
    }

    /// <summary>The night of day 28: the season is written down, its milestone paid, and the next one starts from 0.</summary>
    private static void FinishSeason(GameDb db, StateDocument doc, int endedDay)
    {
        if (endedDay % SeasonRanking.DaysPerSeason != 0) return;
        int index = SeasonRanking.SeasonIndex(endedDay), season = index % 4, year = SeasonRanking.YearOf(index);
        long revenue = doc.Progress.RevenueSeason == index ? doc.Progress.SeasonRevenue : 0;
        (doc.Progress.RevenueSeason, doc.Progress.SeasonRevenue) = (index + 1, 0);
        if (db.SeasonResults.Any(result => result.UserId == doc.UserId && result.Year == year && result.Season == season)) return;
        int league = SeasonRanking.LeagueOf(year), tier = SeasonRanking.TierFor(revenue, season, league);
        bool admin = AdminAccess.IsAdmin(db.Users.Find(doc.UserId));
        var now = DateTime.UtcNow;
        db.SeasonResults.Add(new SeasonResult
        {
            Id = Guid.NewGuid(), UserId = doc.UserId, Year = year, Season = season, League = admin ? 0 : league,
            Revenue = revenue, Tier = tier, FinishedUtc = now, SettledUtc = admin ? now : null
        });
        var rules = SeasonRanking.Rules;
        long gold = 0;
        int seeds = 0;
        if (tier > 0)
        {
            gold = SeasonRanking.TiersOf(season, league)[tier - 1] * rules.RewardPercent / 100;
            doc.Gain(gold, MoneyReason.SeasonReward);
            seeds = rules.RareSeeds[tier - 1];
            // The seeds wait on the server until the bag has room (LeaderRewards).
            if (seeds > 0)
                db.LeaderRewardGrants.Add(new LeaderRewardGrant
                {
                    Id = Guid.NewGuid(), UserId = doc.UserId, Day = $"season:{year}:{season}", Rank = 0,
                    ItemsJson = System.Text.Json.JsonSerializer.Serialize(new[] { new LeaderRewardItem(rules.SeedOfSeason[season], seeds) })
                });
        }
        string name = SeasonRanking.SeasonNames[season];
        var settles = SeasonRanking.PeriodEnd(now) + LeaderRewards.VietnamOffset;
        PlayerNotices.Add(db, doc.UserId, $"Tổng kết mùa {name}, năm {year}^^Doanh thu nông sản và sản phẩm vật nuôi tự làm: {revenue:N0}g.^" +
            (tier > 0 ? $"Bạn đạt mốc {SeasonRanking.TierNames[tier]}! Thưởng {gold:N0}g" + (seeds > 0 ? $" và {seeds} hạt giống hiếm.^" : ".^")
                : $"Mốc Đồng của mùa này là {SeasonRanking.TiersOf(season, league)[0]:N0}g, mùa sau cố lên nhé.^") +
            (tier == SeasonRanking.TierCount ? $"Bạn nhận khung tên Kim Cương và danh hiệu \"{rules.Titles[season]}\".^" : "") +
            (admin || revenue <= 0 ? "" : $"^Thứ hạng giải {SeasonRanking.LeagueNames[league - 1]} được chốt lúc {settles.Hour} giờ (giờ Việt Nam)."));
    }

    /// <summary>
    /// A place on a season board lowers one rent bill of the starter lot: the best discount waiting is used and the others
    /// go with it, as they never add up.
    /// </summary>
    private static int UseRentDiscount(GameDb db, Guid userId)
    {
        var won = db.SeasonResults.Where(result => result.UserId == userId && result.RentDiscount > 0 && result.DiscountUsedUtc == null).ToList();
        foreach (var result in won) result.DiscountUsedUtc = DateTime.UtcNow;
        return won.Count == 0 ? 0 : won.Max(result => result.RentDiscount);
    }

    internal static async Task<SeasonStanding> Standing(GameDb db, Guid userId)
    {
        var doc = Decode(await Load(db, userId));
        int index = SeasonRanking.SeasonIndex(doc.GameDay), season = index % 4, year = SeasonRanking.YearOf(index), league = SeasonRanking.LeagueOf(year);
        long revenue = doc.Progress.RevenueSeason == index ? doc.Progress.SeasonRevenue : 0;
        int tier = SeasonRanking.TierFor(revenue, season, league);
        int discount = await db.SeasonResults.Where(result => result.UserId == userId && result.DiscountUsedUtc == null)
            .MaxAsync(result => (int?)result.RentDiscount) ?? 0;
        return new(season, year, league, revenue, tier, tier < SeasonRanking.TierCount ? SeasonRanking.TiersOf(season, league)[tier] : 0, discount);
    }
}
