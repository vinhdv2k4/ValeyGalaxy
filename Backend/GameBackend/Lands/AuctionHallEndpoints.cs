using Microsoft.EntityFrameworkCore;

/// <summary>
/// One auction, open or over: the shared ones ("public-7") and each farmer's own autumn one ("grand-{user}-{year}").
/// Rows are kept, so this table is also the auction history. The whole session is in FloorJson (AuctionFloor).
/// </summary>
public sealed class AuctionSession
{
    public string Id { get; set; } = "";
    /// <summary>The farmer a private session belongs to; null for the shared ones.</summary>
    public Guid? OwnerId { get; set; }
    public int Round { get; set; }
    public string ParcelId { get; set; } = "";
    public string Status { get; set; } = AuctionStatus.Open;
    public int Seed { get; set; }
    public DateTime EndsAtUtc { get; set; }
    /// <summary>The farmer whose bid stands, and so whose gold is held.</summary>
    public Guid? LeaderId { get; set; }
    /// <summary>The winner as shown: a farmer's name, or an NPC's id.</summary>
    public string Winner { get; set; } = "";
    public bool WinnerIsNpc { get; set; }
    public long Price { get; set; }
    public string FloorJson { get; set; } = "";
    public int Version { get; set; }
    public DateTime? SettledUtc { get; set; }
}

public static class AuctionStatus
{
    public const string Open = "open", Sold = "sold", Unsold = "unsold";
}

/// <summary>An NPC in the room, as the board shows it. LineTurn changes with every new line.</summary>
public record AuctionNpcDto(string Id, string Personality, bool Quit, bool Leading, string Mood, string Line, int LineTurn);
public record AuctionBidDto(string Bidder, bool Npc, bool You, long Amount);
/// <summary>The last session that ended, as farmers still standing in the hall see it.</summary>
public record AuctionHallResult(int Round, string ParcelName, string? Winner, bool Npc, long Price, bool Sold, bool YouWon,
    AuctionNpcDto[] Npcs);

/// <summary>
/// The hall's auction. Phase: "scheduled" (SecondsToOpen counts down to the next session), "gathering" (farmers walk in),
/// "bidding" (SecondsLeft) or "idle" (nothing to sell, or the private session is over).
/// Calls: 0-2, how often the auctioneer has called the price in the last seconds.
/// </summary>
public record AuctionHallResponse(int Round, string Phase, string ParcelId, string ParcelName, string Place, string Info,
    int SoilTiles, long OpeningBid, double SecondsToOpen, double SecondsLeft, int Calls, int ExtensionsLeft, int ExtendSeconds,
    long HighestBid, long MinimumBid, long Step, string? HighestBidder, bool HighestIsNpc, bool YouAreWinning, long YourMoney,
    int Watchers, bool CanBid, string? CannotBidReason, bool Grand, AuctionBidDto[] Bids, AuctionNpcDto[] Npcs, AuctionHallResult? LastResult);

public record AuctionHallBidRequest(Guid RequestId, string? ParcelId, long Amount, bool Grand = false);
public record AuctionHistoryRow(int Round, string ParcelName, string Winner, bool Npc, bool You, long Price, bool Sold, bool Grand, DateTime EndedUtc);
public record AuctionHistory(AuctionHistoryRow[] Rows);

/// <summary>
/// Land auctions. The shared session opens at fixed times of the real day for everybody in the hall; NPCs fill the empty
/// seats. The autumn event's session is one farmer's own, against NPCs. A bid's gold is held at once and given back in full
/// the moment somebody goes over it. The session is played by <see cref="AuctionFloor"/> up to the present whenever anyone
/// looks (and by <see cref="AuctionClock"/>), so nobody has to stay for it to end properly.
/// </summary>
public static partial class TvEconomyEndpoints
{
    public const string AuctionHallLocation = "AuctionHall";
    /// <summary>The same hall with only the farmer and the NPCs in it (the autumn event).</summary>
    public const string GrandAuctionLocation = "GrandAuction";
    private const int HistoryRows = 20;
    private static readonly TimeSpan ResultShownFor = TimeSpan.FromMinutes(2);
    // Announced once per server run: a restart may repeat a notice, never lose a session.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> Announced = new();

    private static void MapAuctionHall(WebApplication app)
    {
        app.MapGet("/api/auction-hall", async (HttpRequest request, GameDb db, bool? grand) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            return Results.Ok(await AuctionHallStatus(db, userId.Value, grand == true));
        });

        app.MapGet("/api/auction-hall/history", async (HttpRequest request, GameDb db) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            var rows = await db.AuctionSessions.AsNoTracking()
                .Where(s => s.SettledUtc != null && (s.OwnerId == null || s.OwnerId == userId))
                .OrderByDescending(s => s.SettledUtc).Take(HistoryRows)
                .Select(s => new { s.Round, s.ParcelId, s.Winner, s.WinnerIsNpc, s.LeaderId, s.Price, s.Status, s.OwnerId, s.SettledUtc })
                .ToListAsync();
            return Results.Ok(new AuctionHistory(rows.Select(s => new AuctionHistoryRow(s.Round, ParcelName(s.ParcelId), s.Winner,
                s.WinnerIsNpc, s.LeaderId == userId, s.Price, s.Status == AuctionStatus.Sold, s.OwnerId != null, s.SettledUtc!.Value)).ToArray()));
        });

        app.MapPost("/api/auction-hall/bid", async (HttpRequest request, AuctionHallBidRequest input, GameDb db) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            if (input.RequestId == Guid.Empty) return Results.BadRequest(new ApiError("Mã giao dịch là bắt buộc."));
            if (!input.Grand && await AdminAccess.IsAdmin(db, userId.Value)) return Results.BadRequest(new ApiError(AdminMarketClosed));
            if (input.Amount < 1 || input.Amount > 999_999_999) return Results.BadRequest(new ApiError("Giá đấu không hợp lệ."));
            // Bids are called out in the hall: a farmer has to be standing there to raise a hand.
            if (!WorldSessionEndpoints.IsPlayerAtLocation(userId.Value, input.Grand ? GrandAuctionLocation : AuctionHallLocation))
                return Results.BadRequest(new ApiError("Bạn phải có mặt ở hội trường đấu giá để trả giá."));
            var session = await CurrentSession(db, input.Grand ? userId : null, attending: true);
            if (session == null || session.Status != AuctionStatus.Open || input.ParcelId != session.ParcelId)
                return Results.Conflict(new ApiError("Phiên đấu giá đã đổi; hãy xem lại bảng giá."));
            if (await db.TvMoneyOperations.AnyAsync(op => op.RequestId == input.RequestId))
                return Results.Conflict(new ApiError("Giao dịch này đã được xử lý."));
            var floor = AuctionFloor.FromJson(session.FloorJson);
            var before = floor.Leader;
            string name = await FarmerName(db, userId.Value);
            if (floor.Bid(userId.Value, name, input.Amount, DateTime.UtcNow) is string refused) return Results.BadRequest(new ApiError(refused));
            if (await AreaLimitError(db, userId.Value) is string full) return Results.BadRequest(new ApiError(full));
            var state = await GameStateEndpoints.Load(db, userId.Value);
            if (state.Money < input.Amount) return Results.BadRequest(new ApiError("Không đủ tiền đặt giá."));

            await using (var transaction = await db.BeginGameTransactionAsync())
            {
                if (!await SaveFloor(db, session, floor, before))
                    return Results.Conflict(new ApiError("Đã có người trả giá trước bạn; hãy xem giá mới."));
                if (!await MoneyLedger.Change(db, userId.Value, -input.Amount, MoneyReason.AuctionBid, state.Version))
                    return Results.Conflict(new ApiError("Số dư đã thay đổi; hãy thử lại."));
                db.TvMoneyOperations.Add(new TvMoneyOperation { RequestId = input.RequestId,
                    OwnerId = userId.Value, ParcelId = session.ParcelId, Action = "Bid" });
                try { await db.SaveChangesAsync(); }
                catch (DbUpdateException) { return Results.Conflict(new ApiError("Giao dịch đấu giá đã thay đổi.")); }
                await transaction.CommitAsync();
            }
            return Results.Ok(await AuctionHallStatus(db, userId.Value, input.Grand));
        });

        // Test tool: the next shared session gathers now.
        app.MapPost("/api/admin/auction/open", async (HttpRequest request, GameDb db) =>
        {
            if (await AdminAccess.Resolve(request, db) == null) return GameStateEndpoints.NotAdmin();
            var session = await CurrentSession(db, null, attending: false);
            if (session == null) return Results.BadRequest(new ApiError("Chưa có lô nào để đấu giá."));
            var floor = AuctionFloor.FromJson(session.FloorJson);
            if (floor.OpensUtc.AddSeconds(-AuctionRules.Table.GatherSeconds) <= DateTime.UtcNow)
                return Results.BadRequest(new ApiError("Phiên đấu giá đang diễn ra rồi."));
            floor = AuctionFloor.Create(session.Seed, floor.Opening, DateTime.UtcNow.AddSeconds(AuctionRules.Table.GatherSeconds));
            await using var transaction = await db.BeginGameTransactionAsync();
            if (!await SaveFloor(db, session, floor, null)) return Results.Conflict(new ApiError("Phiên đấu giá vừa thay đổi; hãy thử lại."));
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Results.Ok();
        });
    }

    private static string ParcelName(string parcelId) =>
        LandCatalog.LotOf(parcelId) is { } lot ? LandCatalog.NameOf(parcelId, lot) : parcelId;

    // Other players only ever see the farmer's name: the login name is half of a sign-in.
    private static async Task<string> FarmerName(GameDb db, Guid user) =>
        await db.Farmers.Where(f => f.UserId == user).Select(f => f.Name).SingleOrDefaultAsync() is { Length: > 0 } name ? name : FarmerNames.Fallback;

    /// <summary>
    /// The shared session (created for the next start when there is none) or a farmer's newest private one, played up to now
    /// and settled when its time is over. Null when there is none.
    /// </summary>
    private static async Task<AuctionSession?> CurrentSession(GameDb db, Guid? owner, bool attending)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            var session = await db.AuctionSessions.AsNoTracking().Where(s => s.OwnerId == owner)
                .OrderByDescending(s => s.Round).FirstOrDefaultAsync();
            if (session == null || session.Status != AuctionStatus.Open)
            {
                if (owner != null) return session;
                if (!await ScheduleSession(db, session)) return null;
                continue;
            }
            var floor = AuctionFloor.FromJson(session.FloorJson);
            var now = DateTime.UtcNow;
            var before = floor.Leader;
            bool changed = attending && now >= floor.OpensUtc.AddSeconds(-AuctionRules.Table.GatherSeconds) &&
                LandCatalog.LotOf(session.ParcelId) is { } lot &&
                floor.Attend(now, owner != null ? 1 : WorldSessionEndpoints.PlayersAtLocation(AuctionHallLocation), lot);
            changed |= floor.Advance(now);
            bool over = now >= floor.EndsUtc;
            if (!changed && !over) return session;
            await using var transaction = await db.BeginGameTransactionAsync();
            if (over) floor.Close();
            // Somebody else moved the session on first: look again.
            if (!await SaveFloor(db, session, floor, before)) { db.ChangeTracker.Clear(); continue; }
            string? news = over ? await Settle(db, session, floor) : null;
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            if (news != null) WorldAnnouncements.Post(news);
            if (!over || owner != null) return await db.AuctionSessions.AsNoTracking().SingleAsync(s => s.Id == session.Id);
        }
        return null;
    }

    /// <summary>
    /// Writes a session that moved on, inside the caller's transaction, and gives the farmer who led before the gold back
    /// if somebody went over it. False when another request changed the session first.
    /// </summary>
    private static async Task<bool> SaveFloor(GameDb db, AuctionSession session, AuctionFloor floor, AuctionBid? before)
    {
        string json = floor.ToJson();
        var leader = floor.Leader;
        int saved = await db.AuctionSessions.Where(s => s.Id == session.Id && s.Version == session.Version && s.Status == AuctionStatus.Open)
            .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.FloorJson, json)
                .SetProperty(s => s.EndsAtUtc, floor.EndsUtc)
                .SetProperty(s => s.LeaderId, leader == null ? null : leader.UserId)
                .SetProperty(s => s.Price, leader == null ? 0L : leader.Amount)
                .SetProperty(s => s.Version, s => s.Version + 1));
        if (saved != 1) return false;
        session.Version++;
        if (before?.UserId is { } beaten && beaten != leader?.UserId &&
            !await MoneyLedger.Change(db, beaten, before.Amount, MoneyReason.AuctionRefund))
            throw new InvalidOperationException("The farmer to refund no longer exists.");
        return true;
    }

    /// <summary>The gavel fell: the lot changes hands. Returns the news for everybody, if any.</summary>
    private static async Task<string?> Settle(GameDb db, AuctionSession session, AuctionFloor floor)
    {
        var now = DateTime.UtcNow;
        var leader = floor.Leader;
        string name = ParcelName(session.ParcelId);
        await db.AuctionSessions.Where(s => s.Id == session.Id).ExecuteUpdateAsync(setters => setters
            .SetProperty(s => s.Status, leader == null ? AuctionStatus.Unsold : AuctionStatus.Sold)
            .SetProperty(s => s.Winner, leader == null ? "" : leader.Name)
            .SetProperty(s => s.WinnerIsNpc, leader != null && leader.IsNpc)
            .SetProperty(s => s.SettledUtc, now));
        if (leader == null) return null;
        bool grand = session.OwnerId != null;
        if (leader.UserId is { } winner)
        {
            if (!grand && await db.TvLandParcels.Where(p => p.Id == session.ParcelId && p.CurrentOwnerId == null)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(p => p.CurrentOwnerId, winner)
                        .SetProperty(p => p.NpcOwner, "").SetProperty(p => p.LeaseExpiresAtUtc, (DateTime?)null)) != 1)
                throw new InvalidOperationException("Auction parcel was already assigned.");
            int slot = await FreeSlot(db, winner);
            // Bidding counts as holding a lot (AreaLimitError), so there is always room.
            if (slot == 0) throw new InvalidOperationException("The winner has no free land slot.");
            db.TvLandHoldings.Add(new TvLandHolding { Id = Guid.NewGuid(), OwnerId = winner,
                ParcelId = session.ParcelId, Name = name, IsPermanent = true, Slot = slot });
            PlayerNotices.Add(db, winner, $"SỔ ĐẤT THỊ TRẤN^^Bạn đã thắng đấu giá {name} với giá {leader.Amount:N0}g. " +
                "Khu đất thuộc về bạn vĩnh viễn, không phải trả tiền thuê.^^Mở TV, chọn kênh Đất đai rồi bấm Đến để sang khu đất mới.");
            return grand ? null : $"{leader.Name} đã thắng đấu giá {name} với giá {leader.Amount:N0}g!";
        }
        if (grand) return null;
        await db.TvLandParcels.Where(p => p.Id == session.ParcelId).ExecuteUpdateAsync(setters => setters
            .SetProperty(p => p.NpcOwner, leader.Name)
            .SetProperty(p => p.LeaseExpiresAtUtc, now.AddHours(AuctionRules.Table.RelistHours)));
        return $"[npc:{leader.Name}] (NPC) đã thắng đấu giá {name} với giá {leader.Amount:N0}g.";
    }

    /// <summary>Puts the next free lot up for the next start of the timetable. False when another request did it first.</summary>
    private static async Task<bool> ScheduleSession(GameDb db, AuctionSession? last)
    {
        var now = DateTime.UtcNow;
        await using var transaction = await db.BeginGameTransactionAsync();
        var parcels = await db.TvLandParcels.Where(p => p.Kind == "Auction").ToListAsync();
        foreach (var back in parcels.Where(p => p.NpcOwner != "" && p.LeaseExpiresAtUtc <= now))
        {
            back.NpcOwner = "";
            back.LeaseExpiresAtUtc = null;
        }
        // Land never runs out: when few lots are left, further ones of the same kinds are measured out.
        int number = parcels.Max(p => LandCatalog.AuctionNumber(p.Id)) ?? 0;
        while (parcels.Count(IsFree) < AuctionRules.Table.FreeLots)
        {
            var parcel = NewParcel(++number);
            parcels.Add(parcel);
            db.TvLandParcels.Add(parcel);
        }
        var free = parcels.Where(IsFree).OrderBy(p => LandCatalog.AuctionNumber(p.Id)).ToList();
        // A lot nobody came for is offered again; after a session with bidders the next in line follows.
        bool again = last is { Status: AuctionStatus.Unsold } && !AuctionFloor.FromJson(last.FloorJson).Attended;
        int previous = last == null ? 0 : LandCatalog.AuctionNumber(last.ParcelId) ?? 0;
        var next = free.FirstOrDefault(p => LandCatalog.AuctionNumber(p.Id) is int at && (again ? at >= previous : at > previous)) ?? free[0];
        int round = (last?.Round ?? await db.TvLandAuctions.MaxAsync(a => (int?)a.Round) - 1 ?? 0) + 1;
        db.AuctionSessions.Add(NewSession($"public-{round}", null, round, next.Id, AuctionRules.NextStart(now)));
        try
        {
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); return true; }
        return true;

        static bool IsFree(TvLandParcel parcel) => parcel.CurrentOwnerId == null && parcel.NpcOwner == "";
    }

    private static TvLandParcel NewParcel(int number)
    {
        string id = $"auction-{number:000}";
        return new TvLandParcel { Id = id, Name = ParcelName(id), Kind = "Auction" };
    }

    private static AuctionSession NewSession(string id, Guid? owner, int round, string parcel, DateTime opens)
    {
        int seed = System.Security.Cryptography.RandomNumberGenerator.GetInt32(int.MaxValue);
        var floor = AuctionFloor.Create(seed, LandCatalog.LotOf(parcel)!.Price, opens);
        return new AuctionSession { Id = id, OwnerId = owner, Round = round, ParcelId = parcel, Seed = seed,
            EndsAtUtc = floor.EndsUtc, FloorJson = floor.ToJson() };
    }

    /// <summary>
    /// Opens a farmer's own autumn auction of the year's rare lot, or finds the one of that year: leaving and coming back
    /// leads to the same session, never to a second one.
    /// </summary>
    internal static async Task OpenGrandAuction(GameDb db, Guid user, int year)
    {
        string id = $"grand-{user:N}-{year}";
        if (await db.AuctionSessions.AnyAsync(s => s.Id == id)) return;
        db.AuctionSessions.Add(NewSession(id, user, year, LandCatalog.GrandLot(year).Id,
            DateTime.UtcNow.AddSeconds(AuctionRules.Table.GatherSeconds)));
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); }
    }

    /// <summary>What happens without anybody looking: sessions that end, the next one's date and its notices.</summary>
    internal static async Task TickAuctions(GameDb db)
    {
        var now = DateTime.UtcNow;
        foreach (var owner in await db.AuctionSessions.AsNoTracking().Where(s => s.OwnerId != null && s.Status == AuctionStatus.Open && s.EndsAtUtc <= now)
                     .Select(s => s.OwnerId).Distinct().ToListAsync())
            await CurrentSession(db, owner, attending: false);
        var session = await CurrentSession(db, null, attending: false);
        if (session == null) return;
        var opens = AuctionFloor.FromJson(session.FloorJson).OpensUtc;
        if (now >= opens) return;
        string name = ParcelName(session.ParcelId);
        if (opens - now <= TimeSpan.FromSeconds(AuctionRules.Table.GatherSeconds))
            Announce(session.Id + "-open", $"Phiên đấu giá {name} sắp bắt đầu! Mở TV để vào hội trường.");
        else if (opens - now <= TimeSpan.FromMinutes(AuctionRules.Table.NoticeMinutes))
            Announce(session.Id + "-soon", $"Còn {Math.Ceiling((opens - now).TotalMinutes):0} phút nữa đấu giá {name}, khởi điểm " +
                $"{LandCatalog.LotOf(session.ParcelId)!.Price:N0}g. Xem trước lô đất ở kênh Đất đai trên TV.");

        static void Announce(string key, string text) { if (Announced.TryAdd(key, 0)) WorldAnnouncements.Post(text); }
    }

    private static async Task<AuctionHallResponse> AuctionHallStatus(GameDb db, Guid userId, bool grand)
    {
        Guid? owner = grand ? userId : null;
        var session = await CurrentSession(db, owner, attending: true);
        var state = await GameStateEndpoints.Load(db, userId);
        var now = DateTime.UtcNow;
        bool open = session is { Status: AuctionStatus.Open };
        var floor = open ? AuctionFloor.FromJson(session!.FloorJson) : null;
        var lot = open ? LandCatalog.LotOf(session!.ParcelId) : null;
        string phase = floor == null ? "idle" : now >= floor.OpensUtc ? "bidding"
            : now >= floor.OpensUtc.AddSeconds(-AuctionRules.Table.GatherSeconds) ? "gathering" : "scheduled";
        double left = phase == "bidding" ? Math.Max(0, (floor!.EndsUtc - now).TotalSeconds) : 0;
        var leader = floor?.Leader;

        var settled = await db.AuctionSessions.AsNoTracking().Where(s => s.OwnerId == owner && s.SettledUtc != null)
            .OrderByDescending(s => s.Round).FirstOrDefaultAsync();
        AuctionHallResult? result = settled == null || !grand && now - settled.SettledUtc!.Value > ResultShownFor ? null
            : new AuctionHallResult(settled.Round, ParcelName(settled.ParcelId), settled.Winner.Length > 0 ? settled.Winner : null, settled.WinnerIsNpc,
                settled.Price, settled.Status == AuctionStatus.Sold, settled.LeaderId == userId, Npcs(AuctionFloor.FromJson(settled.FloorJson)));

        string? cannot = phase != "bidding" ? null
            : !grand && await AdminAccess.IsAdmin(db, userId) ? AdminMarketClosed
            : leader?.UserId == userId ? null : await AreaLimitError(db, userId);
        return new AuctionHallResponse(session?.Round ?? 0, phase, open ? session!.ParcelId : "", open ? ParcelName(session!.ParcelId) : "",
            lot?.Place ?? "", lot == null ? "" : LandCatalog.Describe(lot), lot == null ? 0 : LandCatalog.SoilTiles(lot), floor?.Opening ?? 0,
            phase is "scheduled" or "gathering" ? (floor!.OpensUtc - now).TotalSeconds : 0, left,
            phase != "bidding" ? 0 : left <= 3 ? 2 : left <= 6 ? 1 : 0,
            floor == null ? 0 : AuctionRules.Table.MaxExtensions - floor.Extensions, AuctionRules.Table.ExtendSeconds,
            leader?.Amount ?? 0, floor?.MinimumBid ?? 0, floor?.Step ?? 0, leader?.Name, leader?.IsNpc ?? false, leader != null && leader.UserId == userId,
            state.Money, grand ? 1 : WorldSessionEndpoints.PlayersAtLocation(AuctionHallLocation), phase == "bidding" && cannot == null, cannot, grand,
            floor == null ? [] : floor.Bids.TakeLast(8).Reverse().Select(bid => new AuctionBidDto(bid.Name, bid.IsNpc, bid.UserId == userId, bid.Amount)).ToArray(),
            floor == null ? [] : Npcs(floor), result);

        static AuctionNpcDto[] Npcs(AuctionFloor floor) => floor.Npcs.Select(npc => new AuctionNpcDto(npc.Id,
            AuctionRules.Table.Personalities[npc.Personality].Name, npc.Quit, floor.Leader is { IsNpc: true } first && first.Name == npc.Id,
            npc.Mood, npc.Line, npc.LineTurn)).ToArray();
    }
}

/// <summary>Keeps the auctions going while nobody is in the hall.</summary>
public sealed class AuctionClock(IServiceScopeFactory scopes, ILogger<AuctionClock> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                await TvEconomyEndpoints.TickAuctions(scope.ServiceProvider.GetRequiredService<GameDb>());
            }
            catch (Exception error) { log.LogError(error, "The auction clock could not run."); }
            try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}
