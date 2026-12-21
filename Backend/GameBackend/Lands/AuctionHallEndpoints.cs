using Microsoft.EntityFrameworkCore;

/// <summary>The last session that ended, as farmers still standing in the hall see it.</summary>
public record AuctionHallResult(int Round, string ParcelName, string? Winner, long Price, bool Sold, bool YouWon);

/// <summary>
/// The live land auction in the hall. Phase is "gathering" (farmers walk in, SecondsToOpen counts
/// down), "bidding" (Lewis takes bids; Calls is how many times he has called the current price, 0-2)
/// or "idle" (no plot left to sell).
/// </summary>
public record AuctionHallResponse(int Round, string Phase, string ParcelId, string ParcelName,
    double SecondsToOpen, int Calls, double SecondsToNextCall, int CallSeconds,
    long HighestBid, long MinimumBid, string? HighestBidder, bool YouAreWinning, long YourMoney,
    int Watchers, bool CanBid, AuctionHallResult? LastResult);

public record AuctionHallBidRequest(Guid RequestId, string? ParcelId, long Amount);

/// <summary>
/// Land auction held live in the auction hall (the server's shared community hall) instead of a
/// day-long TV listing. The first farmer to arrive opens a session: everyone gets
/// <see cref="GatherSeconds"/> to walk in, then Lewis takes bids. Each quiet
/// <see cref="CallSeconds"/> he calls the price again; on the third call the plot is sold.
/// A new bid starts the calls over. Bids are held in escrow and refunded when outbid, as before.
/// </summary>
public static partial class TvEconomyEndpoints
{
    public const string AuctionHallLocation = "AuctionHall";
    public const int GatherSeconds = 45;
    public const int CallSeconds = 10;
    private const int CallsToSell = 3;

    private sealed record SettledSession(int Round, string ParcelName, Guid? WinnerId, string? WinnerName,
        long Price, DateTime AtUtc);

    // Only shown to farmers still in the hall: a server restart forgetting it costs nothing.
    private static volatile SettledSession? lastSettled;

    private static void MapAuctionHall(WebApplication app)
    {
        app.MapGet("/api/auction-hall", async (HttpRequest request, GameDb db) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            await SettleAuction(db);
            await OpenAuctionSession(db);
            return Results.Ok(await AuctionHallStatus(db, userId.Value));
        });

        app.MapPost("/api/auction-hall/bid", async (HttpRequest request, AuctionHallBidRequest input, GameDb db) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            if (input.RequestId == Guid.Empty)
                return Results.BadRequest(new ApiError("Mã giao dịch là bắt buộc."));
            if (await AdminAccess.IsAdmin(db, userId.Value))
                return Results.BadRequest(new ApiError(AdminMarketClosed));
            if (input.Amount < OpeningBid || input.Amount > 999_999_999)
                return Results.BadRequest(new ApiError("Giá đấu không hợp lệ."));
            await SettleAuction(db);
            var now = DateTime.UtcNow;
            var auction = await db.TvLandAuctions.AsNoTracking().SingleAsync();
            if (string.IsNullOrEmpty(auction.ParcelId) || input.ParcelId != auction.ParcelId)
                return Results.Conflict(new ApiError("Mã mảnh đất đấu giá đã thay đổi; hãy tải lại."));
            if (auction.OpensAtUtc == null || auction.EndsAtUtc <= now)
                return Results.Conflict(new ApiError("Phiên đấu giá đã kết thúc."));
            if (auction.OpensAtUtc > now)
                return Results.BadRequest(new ApiError("Thị trưởng Lewis chưa mở phiên đấu giá."));
            // Bids are called out in the hall: a farmer has to be standing there to raise a hand.
            if (!WorldSessionEndpoints.IsPlayerAtLocation(userId.Value, AuctionHallLocation))
                return Results.BadRequest(new ApiError("Bạn phải có mặt ở hội trường đấu giá để trả giá."));
            if (auction.HighestBidderId == userId)
                return Results.BadRequest(new ApiError("Bạn đang dẫn đầu phiên đấu giá."));
            if (input.Amount < MinimumBid(auction))
                return Results.BadRequest(new ApiError($"Giá đấu phải từ {MinimumBid(auction):N0}g trở lên."));
            if (!await db.TvLandParcels.AnyAsync(p => p.Id == auction.ParcelId &&
                p.Kind == "Auction" && p.CurrentOwnerId == null))
                return Results.Conflict(new ApiError("Mảnh đất không còn khả dụng để đấu giá."));

            var state = await GameStateEndpoints.Load(db, userId.Value);
            if (state.Money < input.Amount) return Results.BadRequest(new ApiError("Không đủ tiền đặt giá."));
            await using var transaction = await db.BeginGameTransactionAsync();
            if (await db.TvMoneyOperations.AnyAsync(op => op.RequestId == input.RequestId))
                return Results.Conflict(new ApiError("Giao dịch này đã được xử lý."));
            // A new bid starts Lewis's three calls over.
            int won = await db.TvLandAuctions.Where(a => a.Id == auction.Id && a.ParcelId == input.ParcelId &&
                a.Version == auction.Version && a.EndsAtUtc > now)
                .ExecuteUpdateAsync(setters => setters.SetProperty(a => a.HighestBid, input.Amount)
                    .SetProperty(a => a.HighestBidderId, userId)
                    .SetProperty(a => a.EndsAtUtc, now.AddSeconds(CallSeconds * CallsToSell))
                    .SetProperty(a => a.Version, a => a.Version + 1));
            if (won != 1) return Results.Conflict(new ApiError("Đã có người trả giá trước bạn; hãy xem giá mới."));
            int paid = await db.PlayerStates.Where(s => s.UserId == userId && s.Version == state.Version && s.Money >= input.Amount)
                .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Money, s => s.Money - input.Amount)
                    .SetProperty(s => s.Version, s => s.Version + 1));
            if (paid != 1) return Results.Conflict(new ApiError("Số dư đã thay đổi; hãy thử lại."));
            if (auction.HighestBidderId.HasValue)
                await db.PlayerStates.Where(s => s.UserId == auction.HighestBidderId.Value)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Money, s => s.Money + auction.HighestBid)
                        .SetProperty(s => s.Version, s => s.Version + 1));
            db.TvMoneyOperations.Add(new TvMoneyOperation { RequestId = input.RequestId,
                OwnerId = userId.Value, ParcelId = auction.ParcelId, Action = "Bid" });
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException) { return Results.Conflict(new ApiError("Giao dịch đấu giá đã thay đổi.")); }
            await transaction.CommitAsync();
            return Results.Ok(await AuctionHallStatus(db, userId.Value));
        });
    }

    private static long MinimumBid(TvLandAuction auction) =>
        string.IsNullOrEmpty(auction.ParcelId) ? 0 :
        auction.HighestBidderId.HasValue ? auction.HighestBid + BidIncrement : Math.Max(OpeningBid, auction.HighestBid);

    /// <summary>With no session running and a plot still for sale, the farmers start gathering.</summary>
    private static async Task OpenAuctionSession(GameDb db)
    {
        var auction = await db.TvLandAuctions.AsNoTracking().SingleAsync();
        if (auction.OpensAtUtc != null || string.IsNullOrEmpty(auction.ParcelId)) return;
        var opens = DateTime.UtcNow.AddSeconds(GatherSeconds);
        // Only one request wins the version: the others just read the session it opened.
        await db.TvLandAuctions.Where(a => a.Id == auction.Id && a.Version == auction.Version && a.OpensAtUtc == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(a => a.OpensAtUtc, opens)
                .SetProperty(a => a.EndsAtUtc, opens.AddSeconds(CallSeconds * CallsToSell))
                .SetProperty(a => a.Version, a => a.Version + 1));
    }

    private static async Task<AuctionHallResponse> AuctionHallStatus(GameDb db, Guid userId)
    {
        var auction = await db.TvLandAuctions.AsNoTracking().SingleAsync();
        var state = await GameStateEndpoints.Load(db, userId);
        var now = DateTime.UtcNow;
        // Other players only ever see the farmer's name: the login name is half of a sign-in.
        string? bidder = auction.HighestBidderId.HasValue
            ? await db.Farmers.Where(f => f.UserId == auction.HighestBidderId.Value).Select(f => f.Name)
                .SingleOrDefaultAsync() ?? FarmerNames.Fallback
            : null;
        string parcelName = await db.TvLandParcels.Where(p => p.Id == auction.ParcelId)
            .Select(p => p.Name).SingleOrDefaultAsync() ?? "Chưa có đất đấu giá";

        string phase = "idle";
        double toOpen = 0, toNextCall = 0;
        int calls = 0;
        if (!string.IsNullOrEmpty(auction.ParcelId) && auction.OpensAtUtc is { } opens)
        {
            if (now < opens)
            {
                phase = "gathering";
                toOpen = (opens - now).TotalSeconds;
            }
            else
            {
                phase = "bidding";
                double remaining = Math.Max(0, (auction.EndsAtUtc - now).TotalSeconds);
                calls = Math.Clamp(CallsToSell - (int)Math.Ceiling(remaining / CallSeconds), 0, CallsToSell - 1);
                toNextCall = Math.Max(0, remaining - (CallsToSell - 1 - calls) * CallSeconds);
            }
        }

        var settled = lastSettled;
        var lastResult = settled == null || now - settled.AtUtc > TimeSpan.FromMinutes(2) ? null :
            new AuctionHallResult(settled.Round, settled.ParcelName, settled.WinnerName, settled.Price,
                settled.WinnerId.HasValue, settled.WinnerId == userId);
        bool admin = await AdminAccess.IsAdmin(db, userId);
        return new AuctionHallResponse(auction.Round, phase, auction.ParcelId, parcelName, toOpen, calls, toNextCall,
            CallSeconds, auction.HighestBid, MinimumBid(auction), bidder, auction.HighestBidderId == userId, state.Money,
            WorldSessionEndpoints.PlayersAtLocation(AuctionHallLocation), phase == "bidding" && !admin, lastResult);
    }

    /// <summary>After the third call: the plot goes to the highest bidder, or stays for the next session.</summary>
    private static async Task SettleAuction(GameDb db)
    {
        var auction = await db.TvLandAuctions.AsNoTracking().SingleAsync();
        if (string.IsNullOrEmpty(auction.ParcelId) || auction.OpensAtUtc == null ||
            auction.EndsAtUtc > DateTime.UtcNow) return;
        await using var transaction = await db.BeginGameTransactionAsync();
        string nextParcelId = auction.ParcelId;
        if (auction.HighestBidderId.HasValue)
        {
            nextParcelId = await db.TvLandParcels.AsNoTracking()
                .Where(p => p.Kind == "Auction" && p.CurrentOwnerId == null && p.Id != auction.ParcelId)
                .OrderBy(p => p.Id).Select(p => p.Id).FirstOrDefaultAsync() ?? "";
        }
        int changed = await db.TvLandAuctions.Where(a => a.Id == auction.Id && a.Version == auction.Version)
            .ExecuteUpdateAsync(setters => setters.SetProperty(a => a.Round, a => a.Round + 1)
                .SetProperty(a => a.ParcelId, nextParcelId)
                .SetProperty(a => a.OpensAtUtc, (DateTime?)null)
                .SetProperty(a => a.EndsAtUtc, DateTime.UtcNow)
                .SetProperty(a => a.HighestBid, 0L)
                .SetProperty(a => a.HighestBidderId, (Guid?)null)
                .SetProperty(a => a.Version, a => a.Version + 1));
        if (changed != 1) return;
        string parcelName = await db.TvLandParcels.Where(p => p.Id == auction.ParcelId)
            .Select(p => p.Name).SingleOrDefaultAsync() ?? auction.ParcelId;
        string? winnerName = null;
        if (auction.HighestBidderId.HasValue)
        {
            int claimed = await db.TvLandParcels.Where(p => p.Id == auction.ParcelId && p.CurrentOwnerId == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(p => p.CurrentOwnerId, auction.HighestBidderId));
            if (claimed != 1) throw new InvalidOperationException("Auction parcel was already assigned.");
            db.TvLandHoldings.Add(new TvLandHolding { Id = Guid.NewGuid(), OwnerId = auction.HighestBidderId.Value,
                ParcelId = auction.ParcelId, Name = parcelName, IsPermanent = true });
            await db.SaveChangesAsync();
            winnerName = await db.Farmers.Where(f => f.UserId == auction.HighestBidderId.Value).Select(f => f.Name)
                .SingleOrDefaultAsync() ?? FarmerNames.Fallback;
        }
        await transaction.CommitAsync();
        lastSettled = new SettledSession(auction.Round, parcelName, auction.HighestBidderId, winnerName,
            auction.HighestBid, DateTime.UtcNow);
        if (winnerName != null)
            WorldAnnouncements.Post($"{winnerName} đã thắng đấu giá {parcelName} với giá {auction.HighestBid:N0}g!");
    }
}
