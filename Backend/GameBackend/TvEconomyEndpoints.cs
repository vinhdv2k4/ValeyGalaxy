using Microsoft.EntityFrameworkCore;

/// <summary>
/// A lot a farmer holds. Permanent ones lie in one of the farmer's area slots (LandSlots). Those with an end are rented
/// parcels of the old TV channel, no longer offered: they still add tiles to the starter farm until they run out.
/// </summary>
public sealed class TvLandHolding
{
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }
    public string Name { get; set; } = "";
    public string ParcelId { get; set; } = "";
    public bool IsPermanent { get; set; }
    public DateTime? ExpiresAtUtc { get; set; }
    /// <summary>1-10 (LandSlots); 0 when it is no area.</summary>
    public int Slot { get; set; }
}

public sealed class TvLandParcel
{
    /// <summary>The NPC that won the lot; it is offered again at LeaseExpiresAtUtc.</summary>
    public string NpcOwner { get; set; } = "";
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "Rental";
    public Guid? CurrentOwnerId { get; set; }
    public DateTime? LeaseExpiresAtUtc { get; set; }
}

public sealed class TvMoneyOperation
{
    public Guid RequestId { get; set; }
    public Guid OwnerId { get; set; }
    public string ParcelId { get; set; } = "";
    public string Action { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>The auction row used before AuctionSessions; only read to give back a bid it still holds.</summary>
public sealed class TvLandAuction
{
    public Guid Id { get; set; }
    public int Round { get; set; } = 1;
    public string ParcelId { get; set; } = "";
    public DateTime EndsAtUtc { get; set; }
    public long HighestBid { get; set; }
    public Guid? HighestBidderId { get; set; }
    public int Version { get; set; }
    public DateTime? OpensAtUtc { get; set; }
}

/// <summary>One leaderboard row: Score is the gold earned today (Vietnam day), TotalEarnings the lifetime total.</summary>
public record TvLeaderboardEntry(int Rank, string FarmerName, string FarmName,
    long TotalEarnings, long Score, int LandCount);
public record TvLeaderboardResponse(IReadOnlyList<TvLeaderboardEntry> Entries);
/// <summary>One lot on the TV. Status: "owned" (Location is its map), "sale" (Price unlocks it), "next" (up for the coming auction), "auction" (Price is the opening bid) or "taken" (OwnerIsNpc: Owner is an NPC's id).</summary>
public record TvLotDto(string Id, string Name, string Place, string Info, int Width, int Height, int SoilTiles, int Price,
    string Status, string? Owner, string? Location, string LotId, string Map, int X, int Y, bool OwnerIsNpc = false);
public record TvLandResponse(long Money, long RentDebt, long BaseFarmRentPrice, long NextBaseFarmRentDay,
    int FarmTilesUsed, int FarmTileLimit, int AreasHeld, int MaxAreas, IReadOnlyList<TvLotDto> Lots,
    string NextAuctionLot = "", double SecondsToAuction = 0);
public record TvUnlockRequest(Guid RequestId, string? LotId, long? ExpectedPrice = null);

public static partial class TvEconomyEndpoints
{
    public static long BaseFarmRentPrice => Balance.Table.Rent.StarterLotGold;
    public static int BaseFarmRentDays => Balance.Table.Rent.Days;
    /// <summary>Lots measured out from the start; more follow when these are taken (ScheduleSession).</summary>
    private const int AuctionParcelCount = 24;

    public static async Task EnsureTables(GameDb db)
    {
        bool pg = db.Database.IsNpgsql();
        await db.Database.ExecuteSqlRawAsync(pg
            ? """CREATE TABLE IF NOT EXISTS "TvLandHoldings" ("Id" uuid NOT NULL PRIMARY KEY, "OwnerId" uuid NOT NULL REFERENCES "Users" ("Id") ON DELETE CASCADE, "Name" text NOT NULL, "ParcelId" text NOT NULL DEFAULT '', "IsPermanent" boolean NOT NULL, "ExpiresAtUtc" timestamp with time zone, "Slot" integer NOT NULL DEFAULT 0)"""
            : """CREATE TABLE IF NOT EXISTS "TvLandHoldings" ("Id" TEXT NOT NULL PRIMARY KEY, "OwnerId" TEXT NOT NULL REFERENCES "Users" ("Id") ON DELETE CASCADE, "Name" TEXT NOT NULL, "ParcelId" TEXT NOT NULL DEFAULT '', "IsPermanent" INTEGER NOT NULL, "ExpiresAtUtc" TEXT, "Slot" INTEGER NOT NULL DEFAULT 0)""");
        await db.Database.ExecuteSqlRawAsync(
            """CREATE INDEX IF NOT EXISTS "IX_TvLandHoldings_OwnerId" ON "TvLandHoldings" ("OwnerId")""");
        await db.Database.ExecuteSqlRawAsync(pg
            ? """CREATE TABLE IF NOT EXISTS "TvLandAuctions" ("Id" uuid NOT NULL PRIMARY KEY, "Round" integer NOT NULL, "ParcelId" text NOT NULL DEFAULT '', "EndsAtUtc" timestamp with time zone NOT NULL, "HighestBid" bigint NOT NULL, "HighestBidderId" uuid, "Version" integer NOT NULL)"""
            : """CREATE TABLE IF NOT EXISTS "TvLandAuctions" ("Id" TEXT NOT NULL PRIMARY KEY, "Round" INTEGER NOT NULL, "ParcelId" TEXT NOT NULL DEFAULT '', "EndsAtUtc" TEXT NOT NULL, "HighestBid" INTEGER NOT NULL, "HighestBidderId" TEXT, "Version" INTEGER NOT NULL)""");
        if (pg)
        {
            await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "TvLandHoldings" ADD COLUMN IF NOT EXISTS "ParcelId" text NOT NULL DEFAULT ''""");
            await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "TvLandHoldings" ADD COLUMN IF NOT EXISTS "Slot" integer NOT NULL DEFAULT 0""");
            await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "TvLandAuctions" ADD COLUMN IF NOT EXISTS "ParcelId" text NOT NULL DEFAULT ''""");
            await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "TvLandAuctions" ADD COLUMN IF NOT EXISTS "OpensAtUtc" timestamp with time zone""");
        }
        else
        {
            await EnsureSqliteColumn(db, "TvLandHoldings", "ParcelId");
            await EnsureSqliteColumn(db, "TvLandHoldings", "Slot");
            await EnsureSqliteColumn(db, "TvLandAuctions", "ParcelId");
            await EnsureSqliteColumn(db, "TvLandAuctions", "OpensAtUtc");
        }
        await db.Database.ExecuteSqlRawAsync(pg
            ? """CREATE TABLE IF NOT EXISTS "TvLandParcels" ("Id" text NOT NULL PRIMARY KEY, "Name" text NOT NULL, "Kind" text NOT NULL, "CurrentOwnerId" uuid, "LeaseExpiresAtUtc" timestamp with time zone, "NpcOwner" text NOT NULL DEFAULT '')"""
            : """CREATE TABLE IF NOT EXISTS "TvLandParcels" ("Id" TEXT NOT NULL PRIMARY KEY, "Name" TEXT NOT NULL, "Kind" TEXT NOT NULL, "CurrentOwnerId" TEXT, "LeaseExpiresAtUtc" TEXT, "NpcOwner" TEXT NOT NULL DEFAULT '')""");
        if (pg) await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "TvLandParcels" ADD COLUMN IF NOT EXISTS "NpcOwner" text NOT NULL DEFAULT ''""");
        else await EnsureSqliteColumn(db, "TvLandParcels", "NpcOwner");
        await db.Database.ExecuteSqlRawAsync(pg
            ? """CREATE TABLE IF NOT EXISTS "AuctionSessions" ("Id" text NOT NULL PRIMARY KEY, "OwnerId" uuid NULL REFERENCES "Users" ("Id") ON DELETE CASCADE, "Round" integer NOT NULL, "ParcelId" text NOT NULL, "Status" text NOT NULL, "Seed" integer NOT NULL, "EndsAtUtc" timestamp with time zone NOT NULL, "LeaderId" uuid NULL, "Winner" text NOT NULL, "WinnerIsNpc" boolean NOT NULL, "Price" bigint NOT NULL, "FloorJson" text NOT NULL, "Version" integer NOT NULL, "SettledUtc" timestamp with time zone NULL)"""
            : """CREATE TABLE IF NOT EXISTS "AuctionSessions" ("Id" TEXT NOT NULL PRIMARY KEY, "OwnerId" TEXT NULL REFERENCES "Users" ("Id") ON DELETE CASCADE, "Round" INTEGER NOT NULL, "ParcelId" TEXT NOT NULL, "Status" TEXT NOT NULL, "Seed" INTEGER NOT NULL, "EndsAtUtc" TEXT NOT NULL, "LeaderId" TEXT NULL, "Winner" TEXT NOT NULL, "WinnerIsNpc" INTEGER NOT NULL, "Price" INTEGER NOT NULL, "FloorJson" TEXT NOT NULL, "Version" INTEGER NOT NULL, "SettledUtc" TEXT NULL)""");
        await db.Database.ExecuteSqlRawAsync("""CREATE INDEX IF NOT EXISTS "IX_AuctionSessions_OwnerId_Round" ON "AuctionSessions" ("OwnerId", "Round")""");
        await db.Database.ExecuteSqlRawAsync(pg
            ? """CREATE TABLE IF NOT EXISTS "TvMoneyOperations" ("RequestId" uuid NOT NULL PRIMARY KEY, "OwnerId" uuid NOT NULL, "ParcelId" text NOT NULL, "Action" text NOT NULL, "CreatedUtc" timestamp with time zone NOT NULL)"""
            : """CREATE TABLE IF NOT EXISTS "TvMoneyOperations" ("RequestId" TEXT NOT NULL PRIMARY KEY, "OwnerId" TEXT NOT NULL, "ParcelId" TEXT NOT NULL, "Action" TEXT NOT NULL, "CreatedUtc" TEXT NOT NULL)""");
        await db.Database.ExecuteSqlRawAsync("""CREATE INDEX IF NOT EXISTS "IX_TvLandHoldings_ParcelId" ON "TvLandHoldings" ("ParcelId")""");
        await db.Database.ExecuteSqlRawAsync("""UPDATE "TvLandHoldings" SET "ParcelId" = CAST("Id" AS text) WHERE "ParcelId" = ''""");
        // Two farmers can never share a slot, nor one farmer put two lots in it, whatever requests race.
        await db.Database.ExecuteSqlRawAsync(
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_TvLandHoldings_OwnerSlot" ON "TvLandHoldings" ("OwnerId", "Slot") WHERE "Slot" > 0""");
        var parcels = await db.TvLandParcels.Where(parcel => parcel.Kind == "Auction").ToDictionaryAsync(parcel => parcel.Id);
        foreach (var parcel in parcels.Values) parcel.Name = ParcelName(parcel.Id);
        foreach (int number in Enumerable.Range(1, AuctionParcelCount))
            if (NewParcel(number) is var fresh && !parcels.ContainsKey(fresh.Id)) db.TvLandParcels.Add(fresh);
        await db.SaveChangesAsync();
        await PlaceOldHoldings(db);
        await RefundOldAuction(db);
    }

    /// <summary>A bid still held by the auction of before AuctionSessions goes back to its farmer, once.</summary>
    private static async Task RefundOldAuction(GameDb db)
    {
        foreach (var held in await db.TvLandAuctions.AsNoTracking().Where(a => a.HighestBidderId != null).ToListAsync())
        {
            await using var transaction = await db.BeginGameTransactionAsync();
            if (await db.TvLandAuctions.Where(a => a.Id == held.Id && a.HighestBidderId != null).ExecuteUpdateAsync(setters => setters
                    .SetProperty(a => a.HighestBidderId, (Guid?)null).SetProperty(a => a.HighestBid, 0L)) != 1) continue;
            await MoneyLedger.Change(db, held.HighestBidderId!.Value, held.HighestBid, MoneyReason.AuctionRefund);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
    }

    /// <summary>Lots won before the areas existed get a slot each, so that nobody loses land they own.</summary>
    private static async Task PlaceOldHoldings(GameDb db)
    {
        var waiting = await db.TvLandHoldings.Where(holding => holding.IsPermanent && holding.Slot == 0).ToListAsync();
        foreach (var holding in waiting)
        {
            holding.Slot = await FreeSlot(db, holding.OwnerId);
            await db.SaveChangesAsync();
        }
    }

    /// <summary>The farmer's first free area slot, or 0 when every one is taken.</summary>
    private static async Task<int> FreeSlot(GameDb db, Guid owner)
    {
        var taken = await db.TvLandHoldings.Where(holding => holding.OwnerId == owner && holding.Slot > 0)
            .Select(holding => holding.Slot).ToListAsync();
        return Enumerable.Range(1, LandSlots.Count).FirstOrDefault(slot => !taken.Contains(slot));
    }

    /// <summary>
    /// Why the farmer cannot get another area, or null. A bid that leads the auction counts as the lot it may win.
    /// </summary>
    private static async Task<string?> AreaLimitError(GameDb db, Guid owner)
    {
        int held = await db.TvLandHoldings.CountAsync(holding => holding.OwnerId == owner && holding.IsPermanent) +
                   await db.AuctionSessions.CountAsync(session => session.LeaderId == owner && session.Status == AuctionStatus.Open);
        return held < LandCatalog.MaxHeld ? null
            : $"Mỗi người chơi có tối đa {LandCatalog.Table.MaxAreas} khu đất, tính cả nông trại khởi đầu.";
    }

    // The land market is shared with real players, so admin test accounts stay out of it.
    private const string AdminMarketClosed = "Tài khoản admin không được mở khóa hoặc đấu giá đất (dữ liệu dùng chung).";

    /// <summary>
    /// Top ten farmers by the gold they earned on <paramref name="day"/> (a Vietnam calendar day; see
    /// <see cref="DailyEarnings"/>), plus the rank of each one who earned something that day. The
    /// ranking of today also refreshes the name-tag rank cache the world presence reads.
    /// </summary>
    private static async Task<(List<TvLeaderboardEntry> Entries, IReadOnlyDictionary<Guid, int> Ranks)> LoadLeaderboard(
        GameDb db, DateOnly day)
    {
        // Test accounts never rank against real players, and only accounts that created a farmer
        // are playing at all: an account without one has no name to show.
        var adminKeys = AdminAccess.UsernameKeys;
        string key = DailyEarnings.Key(day);
        // Same rule as DailyEarnings.ScoreFor: the day's tally, or the previous-day slot once a
        // sale after midnight has rolled it over.
        var leaders = await (from user in db.Users.AsNoTracking()
                             where !adminKeys.Contains(user.UsernameKey)
                             join farmer in db.Farmers.AsNoTracking() on user.Id equals farmer.UserId
                             join state in db.PlayerStates.AsNoTracking() on user.Id equals state.UserId into states
                             from state in states.DefaultIfEmpty()
                             let score = state == null ? 0L
                                 : state.TodayKey == key ? state.TodayEarnings
                                 : state.PrevKey == key ? state.PrevEarnings : 0L
                             orderby score descending, user.Username
                             select new { user.Id, user.Username, Farmer = farmer.Name, Farm = farmer.FarmName,
                                 TotalEarnings = state == null ? 0L : state.TotalEarnings, Score = score })
            .Take(10).ToListAsync();
        var ids = leaders.Select(x => x.Id).ToArray();
        var now = DateTime.UtcNow;
        var counts = await db.TvLandHoldings.AsNoTracking()
            .Where(h => ids.Contains(h.OwnerId) && (h.IsPermanent || h.ExpiresAtUtc > now))
            .GroupBy(h => h.OwnerId).Select(g => new { Id = g.Key, Count = g.Count() }).ToListAsync();
        var byOwner = counts.ToDictionary(x => x.Id, x => x.Count);
        // Standard competition ranking: equal scores share a rank (1, 1, 3).
        var entries = new List<TvLeaderboardEntry>(leaders.Count);
        var ranks = new Dictionary<Guid, int>(leaders.Count);
        int rank = 0;
        for (int index = 0; index < leaders.Count; index++)
        {
            var p = leaders[index];
            if (index == 0 || p.Score != leaders[index - 1].Score) rank = index + 1;
            // Never expose the login username.
            string name = string.IsNullOrWhiteSpace(p.Farmer) ? FarmerNames.Fallback : p.Farmer;
            entries.Add(new TvLeaderboardEntry(rank, name, p.Farm ?? "",
                p.TotalEarnings, p.Score, byOwner.GetValueOrDefault(p.Id)));
            // Honours are earned: a farmer with nothing earned that day shows no badge and wins nothing.
            if (p.Score > 0) ranks[p.Id] = rank;
        }
        if (day == DailyEarnings.Today())
            RankCaches[db.Database.GetConnectionString() ?? ""] = new LeaderRankCache(now, ranks);
        return (entries, ranks);
    }

    /// <summary>
    /// Today's leaderboard rank of each top farmer who earned something today, for name tags. World
    /// presence asks ten times a second per player, so the ranking is re-read at most every few seconds.
    /// </summary>
    public static async Task<IReadOnlyDictionary<Guid, int>> LeaderRanks(GameDb db)
    {
        string key = db.Database.GetConnectionString() ?? "";
        if (RankCaches.TryGetValue(key, out var cached) && DateTime.UtcNow - cached.LoadedUtc < RankCacheLifetime)
            return cached.Ranks;
        return (await LoadLeaderboard(db, DailyEarnings.Today())).Ranks;
    }

    /// <summary>Ranks of the farmers who earned something on <paramref name="day"/> (for its midnight prizes).</summary>
    public static async Task<IReadOnlyDictionary<Guid, int>> RanksForDay(GameDb db, DateOnly day) =>
        (await LoadLeaderboard(db, day)).Ranks;

    private sealed record LeaderRankCache(DateTime LoadedUtc, IReadOnlyDictionary<Guid, int> Ranks);
    private static readonly TimeSpan RankCacheLifetime = TimeSpan.FromSeconds(10);
    // Keyed by database so separate test hosts in one process never share a ranking.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, LeaderRankCache> RankCaches =
        new(StringComparer.Ordinal);

    public static void MapTvEconomy(this WebApplication app)
    {
        app.MapGet("/api/tv/leaderboard", async (HttpRequest request, GameDb db) =>
        {
            if (await AuthTokens.ResolveUserId(request, db) == null) return Results.Unauthorized();
            var (entries, _) = await LoadLeaderboard(db, DailyEarnings.Today());
            return Results.Ok(new TvLeaderboardResponse(entries));
        });
        app.MapGet("/api/tv/land", async (HttpRequest request, GameDb db) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            return Results.Ok(await LandStatus(db, userId.Value));
        });

        // A small lot: one fee, then the farmer's for good. It is ready to work at once.
        app.MapPost("/api/tv/land/unlock", async (HttpRequest request, TvUnlockRequest input, GameDb db) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            if (await AdminAccess.IsAdmin(db, userId.Value))
                return Results.BadRequest(new ApiError(AdminMarketClosed));
            if (input.RequestId == Guid.Empty)
                return Results.BadRequest(new ApiError("Mã giao dịch là bắt buộc."));
            var lot = LandCatalog.SmallLots.FirstOrDefault(lot => lot.Id == input.LotId);
            if (lot == null) return Results.BadRequest(new ApiError("Lô đất này không mở khóa bằng phí được."));
            await using var transaction = await db.BeginGameTransactionAsync();
            if (await db.TvMoneyOperations.AnyAsync(op => op.RequestId == input.RequestId))
                return Results.Conflict(new ApiError("Giao dịch này đã được xử lý."));
            var state = await GameStateEndpoints.Load(db, userId.Value);
            if (await db.TvLandHoldings.AnyAsync(h => h.OwnerId == userId && h.ParcelId == lot.Id))
                return Results.BadRequest(new ApiError("Bạn đã sở hữu khu đất này."));
            if (state.RentDebt > 0) return Results.BadRequest(new ApiError("Hãy thanh toán hóa đơn trong hộp thư trước khi mở khóa thêm đất."));
            if (await AreaLimitError(db, userId.Value) is string full) return Results.BadRequest(new ApiError(full));
            if (input.ExpectedPrice is long expected && expected != lot.Price)
                return Results.Conflict(new ApiError("Phí mở khóa đã thay đổi. Hãy tải lại kênh đất đai."));
            if (state.Money < lot.Price) return Results.BadRequest(new ApiError($"Bạn cần {lot.Price:N0}g để mở khóa khu đất này."));
            int slot = await FreeSlot(db, userId.Value);
            if (slot == 0 || !await MoneyLedger.Change(db, userId.Value, -lot.Price, MoneyReason.LandUnlock, state.Version))
                return Results.Conflict(new ApiError("Số dư đã thay đổi; hãy thử lại."));
            db.TvLandHoldings.Add(new TvLandHolding { Id = Guid.NewGuid(), OwnerId = userId.Value,
                ParcelId = lot.Id, Name = lot.Name, IsPermanent = true, Slot = slot });
            db.TvMoneyOperations.Add(new TvMoneyOperation { RequestId = input.RequestId,
                OwnerId = userId.Value, ParcelId = lot.Id, Action = "Unlock" });
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException) { return Results.Conflict(new ApiError("Giao dịch đất đã thay đổi; hãy thử lại.")); }
            await transaction.CommitAsync();
            return Results.Ok(await LandStatus(db, userId.Value));
        });

        MapAuctionHall(app);
    }

    private static async Task<TvLandResponse> LandStatus(GameDb db, Guid ownerId)
    {
        var state = await GameStateEndpoints.Load(db, ownerId);
        var held = await GameStateEndpoints.HeldLands(db, ownerId);
        var parcels = await (from parcel in db.TvLandParcels.AsNoTracking()
                             where parcel.Kind == "Auction"
                             join farmer in db.Farmers.AsNoTracking() on parcel.CurrentOwnerId equals farmer.UserId into owners
                             from owner in owners.DefaultIfEmpty()
                             orderby parcel.Id
                             select new { parcel.Id, parcel.CurrentOwnerId, parcel.NpcOwner, Owner = owner == null ? null : owner.Name }).ToListAsync();
        var session = await CurrentSession(db, null, attending: false);
        string coming = session?.ParcelId ?? "";

        TvLotDto Row(string id, LandLot lot, string status, string? owner = null, string? location = null) =>
            new(id, LandCatalog.NameOf(id, lot), lot.Place, LandCatalog.Describe(lot), lot.Width, lot.Height,
                LandCatalog.SoilTiles(lot), lot.Price, status, owner, location, lot.Id, lot.Map, lot.X, lot.Y);
        // The farmer's own first, then what can be unlocked, then the auction's.
        var lots = held.Select(land => Row(land.ParcelId, land.Lot, "owned", location: land.Location)).ToList();
        lots.AddRange(LandCatalog.SmallLots.Where(lot => held.All(land => land.ParcelId != lot.Id)).Select(lot => Row(lot.Id, lot, "sale")));
        foreach (var parcel in parcels.OrderBy(parcel => parcel.Id != coming))
            if (parcel.CurrentOwnerId != ownerId && LandCatalog.LotOf(parcel.Id) is { } lot)
                lots.Add(parcel.NpcOwner != "" ? Row(parcel.Id, lot, "taken", parcel.NpcOwner) with { OwnerIsNpc = true }
                    : parcel.CurrentOwnerId == null ? Row(parcel.Id, lot, parcel.Id == coming ? "next" : "auction")
                    : Row(parcel.Id, lot, "taken", string.IsNullOrWhiteSpace(parcel.Owner) ? FarmerNames.Fallback : parcel.Owner));
        long nextRentDay = ((long)Math.Max(1, state.GameDay) - 1) / BaseFarmRentDays * BaseFarmRentDays
            + BaseFarmRentDays + 1;
        return new TvLandResponse(state.Money, state.RentDebt, BaseFarmRentPrice, nextRentDay,
            GameStateEndpoints.FarmTilesUsed(db, state), GameStateEndpoints.FarmTileLimit(db, ownerId, DateTime.UtcNow),
            held.Count + 1, LandCatalog.Table.MaxAreas, lots, coming,
            session == null ? 0 : Math.Max(0, (AuctionFloor.FromJson(session.FloorJson).OpensUtc - DateTime.UtcNow).TotalSeconds));
    }

    private static async Task EnsureSqliteColumn(GameDb db, string table, string column)
    {
        await db.Database.OpenConnectionAsync();
        try
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = $"PRAGMA table_info(\"{table}\")";
            bool exists = false;
            await using (var reader = await command.ExecuteReaderAsync())
                while (await reader.ReadAsync())
                    if (reader.GetString(1) == column) exists = true;
            if (!exists)
            {
                string sql = (table, column) switch
                {
                    ("TvLandHoldings", "ParcelId") => """ALTER TABLE "TvLandHoldings" ADD COLUMN "ParcelId" TEXT NOT NULL DEFAULT ''""",
                    ("TvLandHoldings", "Slot") => """ALTER TABLE "TvLandHoldings" ADD COLUMN "Slot" INTEGER NOT NULL DEFAULT 0""",
                    ("TvLandParcels", "NpcOwner") => """ALTER TABLE "TvLandParcels" ADD COLUMN "NpcOwner" TEXT NOT NULL DEFAULT ''""",
                    ("TvLandAuctions", "ParcelId") => """ALTER TABLE "TvLandAuctions" ADD COLUMN "ParcelId" TEXT NOT NULL DEFAULT ''""",
                    ("TvLandAuctions", "OpensAtUtc") => """ALTER TABLE "TvLandAuctions" ADD COLUMN "OpensAtUtc" TEXT""",
                    _ => throw new InvalidOperationException("Unexpected parcel table.")
                };
                await db.Database.ExecuteSqlRawAsync(sql);
            }
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }
}
