using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>The land auctions: how NPCs bid, whose gold is held, and who owns the lot when the gavel falls.</summary>
[Collection("Database")]
public sealed class AuctionTests
{
    private static readonly DateTime Noon = new(2026, 12, 23, 5, 0, 0, DateTimeKind.Utc);
    private static readonly LandLot Lot = LandCatalog.LotOf("auction-003")!;

    private static AuctionFloor Attended(int seed, int farmers = 1)
    {
        var floor = AuctionFloor.Create(seed, Lot.Price, Noon);
        Assert.True(floor.Attend(Noon.AddSeconds(-10), farmers, Lot));
        return floor;
    }

    [Fact]
    public void TheSameSeedPlaysTheSameSessionHoweverOftenItIsLookedAt()
    {
        var once = Attended(77);
        once.Advance(Noon.AddHours(1));
        var often = Attended(77);
        for (int second = -5; second < 400; second++)
        {
            often = AuctionFloor.FromJson(often.ToJson());
            often.Advance(Noon.AddSeconds(second * 0.5));
        }
        often.Advance(Noon.AddHours(1));
        Assert.Equal(once.ToJson(), often.ToJson());
        Assert.NotEmpty(once.Bids);
        Assert.NotEqual(once.ToJson(), new Func<string>(() => { var other = Attended(78); other.Advance(Noon.AddHours(1)); return other.ToJson(); })());
    }

    [Fact]
    public void NpcsStayWithinTheirBudgetAndTheRules()
    {
        var winners = new HashSet<string>();
        for (int seed = 0; seed < 300; seed++)
        {
            var floor = Attended(seed);
            Assert.InRange(floor.Npcs.Count, 3, 5);
            Assert.True(floor.Npcs.Select(npc => npc.Personality).Distinct().Count() >= 3);
            floor.Advance(Noon.AddHours(1));
            long price = 0;
            foreach (var bid in floor.Bids)
            {
                Assert.True(bid.Amount >= (price == 0 ? Lot.Price : price + AuctionFloor.StepAt(price)));
                Assert.InRange(bid.AtUtc, Noon, floor.EndsUtc);
                price = bid.Amount;
                var npc = floor.Npcs.Single(npc => npc.Id == bid.Name);
                Assert.True(bid.Amount <= npc.Budget);
                if (npc.Personality == "sniper") Assert.True((floor.EndsUtc - bid.AtUtc).TotalSeconds <= 14 + 10 * AuctionRules.Table.MaxExtensions);
            }
            Assert.InRange(floor.Extensions, 0, AuctionRules.Table.MaxExtensions);
            Assert.True(floor.EndsUtc <= Noon.AddSeconds(AuctionRules.Table.BiddingSeconds + AuctionRules.Table.ExtendSeconds * AuctionRules.Table.MaxExtensions));
            // The lot goes for a sensible part of its worth, not for the opening price nor far beyond.
            Assert.InRange(price, AuctionRules.Worth(Lot) * 40 / 100, AuctionRules.Worth(Lot) * 150 / 100);
            floor.Close();
            Assert.Equal("win", floor.Npcs.Single(npc => npc.Id == floor.Leader!.Name).Mood);
            winners.Add(floor.Npcs.Single(npc => npc.Id == floor.Leader!.Name).Personality);
        }
        Assert.True(winners.Count >= 3);
    }

    [Fact]
    public void FarmersFillTheRoomAndNobodyMeansNoBids()
    {
        Assert.Equal(5, Attended(1, 1).Npcs.Count);
        Assert.Equal(3, Attended(1, 3).Npcs.Count);
        Assert.Empty(Attended(1, 6).Npcs);
        var empty = AuctionFloor.Create(1, Lot.Price, Noon);
        Assert.False(empty.Advance(Noon.AddHours(1)));
        Assert.Null(empty.Leader);
    }

    [Fact]
    public void ALastSecondBidAddsTimeOnlySoOften()
    {
        var floor = Attended(5, farmers: 6);
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        Assert.NotNull(floor.Bid(a, "A", Lot.Price, Noon.AddSeconds(-1)));
        Assert.NotNull(floor.Bid(a, "A", Lot.Price - 1, Noon));
        Assert.Null(floor.Bid(a, "A", Lot.Price, Noon.AddSeconds(1)));
        Assert.Equal(0, floor.Extensions);
        Assert.NotNull(floor.Bid(a, "A", 1_000_000, Noon.AddSeconds(2)));
        // The same price again is no bid: the first one stands.
        Assert.NotNull(floor.Bid(b, "B", Lot.Price, Noon.AddSeconds(2)));
        for (int i = 0; i < AuctionRules.Table.MaxExtensions + 1; i++)
        {
            var end = floor.EndsUtc;
            Assert.Null(floor.Bid(i % 2 == 0 ? b : a, "X", floor.MinimumBid, end.AddSeconds(-1)));
            Assert.Equal(i < AuctionRules.Table.MaxExtensions ? end.AddSeconds(AuctionRules.Table.ExtendSeconds - 1) : end, floor.EndsUtc);
        }
        Assert.NotNull(floor.Bid(b, "B", floor.MinimumBid, floor.EndsUtc));
    }

    [Fact]
    public void SessionsStartOnVietnamsClock()
    {
        // 12:00 in Vietnam; every two hours.
        Assert.Equal(Noon.AddMinutes(AuctionRules.Table.EveryMinutes), AuctionRules.NextStart(Noon));
        Assert.Equal(Noon, AuctionRules.NextStart(Noon.AddSeconds(-1)));
        Assert.Equal(new DateTime(2026, 12, 23, 17, 0, 0, DateTimeKind.Utc), AuctionRules.NextStart(new DateTime(2026, 12, 23, 16, 59, 0, DateTimeKind.Utc)));
    }

    private sealed class World : IDisposable
    {
        public required string Folder;
        public required WebApplicationFactory<Program> Factory;

        public void Dispose()
        {
            Factory.Dispose();
            try { Directory.Delete(Folder, true); } catch (IOException) { }
        }

        public async Task<T> Db<T>(Func<GameDb, Task<T>> work)
        {
            using var scope = Factory.Services.CreateScope();
            return await work(scope.ServiceProvider.GetRequiredService<GameDb>());
        }

        public async Task<(HttpClient Client, Guid Id)> Farmer(string name, long money, string hall = TvEconomyEndpoints.AuctionHallLocation)
        {
            var client = Factory.CreateClient();
            string user = "auction" + name.ToLowerInvariant();
            using var registration = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest(user, user + "@example.com", "Password123!", "Password123!"));
            registration.EnsureSuccessStatusCode();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await registration.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.PutAsJsonAsync("/api/farmer", new FarmerDto(name, "Farm", "Đất", 0, 0, 0, 0, 0, 0, 0, 0, 0))).EnsureSuccessStatusCode();
            await client.GetFromJsonAsync<GameSnapshot>("/api/game/state");
            var id = await Db(db => db.Users.Where(u => u.Username == user).Select(u => u.Id).SingleAsync());
            await Db(db => db.PlayerStates.Where(s => s.UserId == id).ExecuteUpdateAsync(set => set.SetProperty(s => s.Money, money)));
            await Stand(client, hall);
            return (client, id);
        }

        public static async Task Stand(HttpClient client, string location) => (await client.PostAsJsonAsync("/api/world/presence/sync",
            new WorldPlayerSyncRequest(32.5f, -20.5f, 0, 1, location))).EnsureSuccessStatusCode();

        public Task<long> Money(Guid id) => Db(db => db.PlayerStates.Where(s => s.UserId == id).Select(s => s.Money).SingleAsync());

        /// <summary>Changes the shared session's floor (its clock, or its NPCs).</summary>
        public Task<int> Edit(Action<AuctionFloor> change) => Db(async db =>
        {
            var session = await db.AuctionSessions.SingleAsync(s => s.OwnerId == null && s.Status == AuctionStatus.Open);
            var floor = AuctionFloor.FromJson(session.FloorJson);
            change(floor);
            session.FloorJson = floor.ToJson();
            session.EndsAtUtc = floor.EndsUtc;
            return await db.SaveChangesAsync();
        });

        /// <summary>The session is running, with no NPC to disturb the farmers.</summary>
        public Task<int> OpenWithoutNpcs() => Edit(floor =>
        {
            floor.OpensUtc = DateTime.UtcNow.AddSeconds(-1);
            floor.EndsUtc = DateTime.UtcNow.AddSeconds(60);
            floor.Attended = true;
        });
    }

    private static World Start()
    {
        string folder = Path.Combine(Path.GetTempPath(), "doan-auction-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return new World { Folder = folder, Factory = DatabaseTestServer.Create(Path.Combine(folder, "auction.db"), "AuctionTestsSecret_2026_LongEnoughToSign!") };
    }

    private static Task<AuctionHallResponse?> Hall(HttpClient client, bool grand = false) =>
        client.GetFromJsonAsync<AuctionHallResponse>("/api/auction-hall" + (grand ? "?grand=true" : ""));

    private static Task<HttpResponseMessage> Bid(HttpClient client, long amount, string parcel = "auction-001", Guid? request = null, bool grand = false) =>
        client.PostAsJsonAsync("/api/auction-hall/bid", new AuctionHallBidRequest(request ?? Guid.NewGuid(), parcel, amount, grand));

    [Fact]
    public async Task GoldIsHeldRefundedAndPaysForTheLot()
    {
        using var world = Start();
        var (alice, aliceId) = await world.Farmer("Alice", 9000);
        var (bob, bobId) = await world.Farmer("Bob", 9000);
        var hall = (await Hall(alice))!;
        Assert.Equal(("scheduled", "auction-001"), (hall.Phase, hall.ParcelId));
        Assert.InRange(hall.SecondsToOpen, 0, AuctionRules.Table.EveryMinutes * 60);
        Assert.Equal(HttpStatusCode.BadRequest, (await Bid(alice, 5000)).StatusCode);

        await world.OpenWithoutNpcs();
        Assert.Equal("bidding", (await Hall(alice))!.Phase);
        // Only farmers standing in the hall can raise a hand, for this lot, from the opening price, with their own gold.
        await World.Stand(alice, "Farm");
        Assert.Equal(HttpStatusCode.BadRequest, (await Bid(alice, 5000)).StatusCode);
        await World.Stand(alice, TvEconomyEndpoints.AuctionHallLocation);
        Assert.Equal(HttpStatusCode.Conflict, (await Bid(alice, 5000, "auction-002")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Bid(alice, 4999)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Bid(alice, 9001)).StatusCode);

        var request = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, (await Bid(alice, 5000, request: request)).StatusCode);
        Assert.Equal(4000, await world.Money(aliceId));
        Assert.NotEqual(HttpStatusCode.OK, (await Bid(alice, 6000, request: request)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Bid(bob, 5100)).StatusCode);
        var raised = (await (await Bid(bob, 5400)).Content.ReadFromJsonAsync<AuctionHallResponse>())!;
        Assert.True(raised.YouAreWinning);
        Assert.Equal(("Bob", 5400L, 5600L), (raised.HighestBidder, raised.HighestBid, raised.MinimumBid));
        Assert.Equal((9000L, 3600L), (await world.Money(aliceId), await world.Money(bobId)));

        // Bob leaves the game; the lot is still his when time runs out, once, whoever looks.
        await World.Stand(bob, "Farm");
        await world.Edit(floor => floor.EndsUtc = DateTime.UtcNow.AddSeconds(-1));
        var looks = await Task.WhenAll(Hall(alice), Hall(alice), Hall(bob));
        var after = (await Hall(bob))!;
        Assert.Equal(("scheduled", "auction-002", 2), (after.Phase, after.ParcelId, after.Round - raised.Round + 1));
        Assert.True(after.LastResult is { Sold: true, YouWon: true, Price: 5400, Npc: false });
        Assert.Equal((9000L, 3600L), (await world.Money(aliceId), await world.Money(bobId)));
        Assert.Equal(1, await world.Db(db => db.TvLandHoldings.CountAsync()));
        var land = (await bob.GetFromJsonAsync<TvLandResponse>("/api/tv/land"))!;
        Assert.Equal("Land_1", Assert.Single(land.Lots, lot => lot is { Id: "auction-001", Status: "owned" }).Location);
        Assert.Equal("auction-002", Assert.Single(land.Lots, lot => lot.Status == "next").Id);
        Assert.Equal("Bob", Assert.Single((await alice.GetFromJsonAsync<TvLandResponse>("/api/tv/land"))!.Lots, lot => lot.Status == "taken").Owner);
        var area = Assert.Single((await bob.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!.LandAreas);
        Assert.Equal(("Land_1", "auction-001", "Farm_Ranching"), (area.Location, area.LotId, area.Map));

        // The winner gets a letter, once.
        var letter = Assert.Single((await bob.GetFromJsonAsync<PlayerNoticeList>("/api/notices"))!.Notices);
        Assert.Contains("5,400", letter.Body.Replace('.', ','));
        await alice.PostAsJsonAsync("/api/notices/read", new ReadNoticesRequest([letter.Id]));
        Assert.Single((await bob.GetFromJsonAsync<PlayerNoticeList>("/api/notices"))!.Notices);
        await bob.PostAsJsonAsync("/api/notices/read", new ReadNoticesRequest([letter.Id]));
        Assert.Empty((await bob.GetFromJsonAsync<PlayerNoticeList>("/api/notices"))!.Notices);
        var row = Assert.Single((await alice.GetFromJsonAsync<AuctionHistory>("/api/auction-hall/history"))!.Rows);
        Assert.Equal(("Bob", false, 5400L), (row.Winner, row.You, row.Price));
    }

    [Fact]
    public async Task AnNpcGoesOverAFarmerAndTheGoldComesBack()
    {
        using var world = Start();
        var (alice, id) = await world.Farmer("Alice", 9000);
        await Hall(alice);
        await world.OpenWithoutNpcs();
        await Hall(alice);
        await world.Edit(floor => floor.Npcs.Add(new AuctionNpc { Id = "Pierre", Personality = "aggressive", Budget = 7000, Limit = 7000 }));
        await world.Edit(floor => floor.NextNpcUtc = DateTime.UtcNow.AddMinutes(5));
        Assert.Equal(HttpStatusCode.OK, (await Bid(alice, 5000)).StatusCode);
        Assert.Equal(4000, await world.Money(id));
        await world.Edit(floor => floor.NextNpcUtc = DateTime.UtcNow.AddMilliseconds(-10));
        var hall = (await Hall(alice))!;
        Assert.Equal(("Pierre", true, false), (hall.HighestBidder, hall.HighestIsNpc, hall.YouAreWinning));
        Assert.Equal(9000, await world.Money(id));
        Assert.Equal("bid", Assert.Single(hall.Npcs).Mood);

        await world.Edit(floor => { floor.NextNpcUtc = DateTime.UtcNow.AddMinutes(5); floor.EndsUtc = DateTime.UtcNow.AddSeconds(-1); });
        var after = (await Hall(alice))!;
        Assert.True(after.LastResult is { Sold: true, Npc: true, YouWon: false, Winner: "Pierre" });
        Assert.Equal(9000, await world.Money(id));
        var lot = Assert.Single((await alice.GetFromJsonAsync<TvLandResponse>("/api/tv/land"))!.Lots, lot => lot.Id == "auction-001");
        Assert.Equal(("taken", "Pierre", true), (lot.Status, lot.Owner, lot.OwnerIsNpc));

        // A while later the NPC's lot is offered again.
        await world.Db(db => db.TvLandParcels.Where(p => p.Id == "auction-001").ExecuteUpdateAsync(set => set.SetProperty(p => p.LeaseExpiresAtUtc, DateTime.UtcNow.AddMinutes(-1))));
        await world.Edit(floor => floor.EndsUtc = DateTime.UtcNow.AddSeconds(-1));
        await Hall(alice);
        lot = Assert.Single((await alice.GetFromJsonAsync<TvLandResponse>("/api/tv/land"))!.Lots, lot => lot.Id == "auction-001");
        Assert.Equal("auction", lot.Status);
    }

    [Fact]
    public async Task NobodyBiddingFullHandsAndTheOldAuctionAreHandled()
    {
        using var world = Start();
        var (alice, id) = await world.Farmer("Alice", 100_000);
        // Nobody came: the same lot is offered at the next start.
        var first = (await Hall(alice))!;
        await world.Edit(floor => { floor.OpensUtc = DateTime.UtcNow.AddMinutes(-9); floor.EndsUtc = DateTime.UtcNow.AddMinutes(-8); });
        var second = (await Hall(alice))!;
        Assert.Equal((first.ParcelId, first.Round + 1), (second.ParcelId, second.Round));
        Assert.True(second.LastResult is { Sold: false, Winner: null });

        // Nine lots besides the farm: no more bids. One fewer, and the bid itself counts as the tenth.
        await world.Db(async db =>
        {
            for (int slot = 1; slot <= 9; slot++)
                db.TvLandHoldings.Add(new TvLandHolding { Id = Guid.NewGuid(), OwnerId = id, ParcelId = "auction-" + (100 + slot), Name = "x", IsPermanent = true, Slot = slot });
            return await db.SaveChangesAsync();
        });
        await world.OpenWithoutNpcs();
        var full = (await Hall(alice))!;
        Assert.False(full.CanBid);
        Assert.NotNull(full.CannotBidReason);
        Assert.Equal(HttpStatusCode.BadRequest, (await Bid(alice, 5000)).StatusCode);
        await world.Db(db => db.TvLandHoldings.Where(h => h.Slot == 9).ExecuteDeleteAsync());
        Assert.Equal(HttpStatusCode.OK, (await Bid(alice, 5000)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await alice.PostAsJsonAsync("/api/tv/land/unlock", new TvUnlockRequest(Guid.NewGuid(), "small-001"))).StatusCode);
        await world.Edit(floor => floor.EndsUtc = DateTime.UtcNow.AddSeconds(-1));
        await Hall(alice);
        Assert.Equal(9, await world.Db(db => db.TvLandHoldings.CountAsync(h => h.OwnerId == id && h.Slot > 0)));

        // Free land never runs out, and a bid the old auction still held is given back once.
        await world.Db(db => db.TvLandParcels.Where(p => p.CurrentOwnerId == null).ExecuteUpdateAsync(set => set.SetProperty(p => p.CurrentOwnerId, id)));
        await world.Edit(floor => floor.EndsUtc = DateTime.UtcNow.AddSeconds(-1));
        Assert.Equal("auction-025", (await Hall(alice))!.ParcelId);
        await world.Db(async db =>
        {
            db.TvLandAuctions.Add(new TvLandAuction { Id = Guid.NewGuid(), ParcelId = "auction-001", HighestBid = 700, HighestBidderId = id, EndsAtUtc = DateTime.UtcNow });
            return await db.SaveChangesAsync();
        });
        long before = await world.Money(id);
        for (int i = 0; i < 2; i++) await world.Db(async db => { await TvEconomyEndpoints.EnsureTables(db); return 0; });
        Assert.Equal(before + 700, await world.Money(id));
    }

    [Fact]
    public async Task TheAutumnAuctionIsTheFarmersOwn()
    {
        using var world = Start();
        var (alice, id) = await world.Farmer("Alice", 900_000, TvEconomyEndpoints.GrandAuctionLocation);
        var (bob, _) = await world.Farmer("Bob", 900_000, TvEconomyEndpoints.GrandAuctionLocation);
        Assert.Equal("idle", (await Hall(alice, true))!.Phase);
        for (int i = 0; i < 2; i++) await world.Db(async db => { await TvEconomyEndpoints.OpenGrandAuction(db, id, 1); return 0; });
        var hall = (await Hall(alice, true))!;
        Assert.Equal(("gathering", "grand-001", 5), (hall.Phase, hall.ParcelId, hall.Npcs.Length));
        Assert.Equal("idle", (await Hall(bob, true))!.Phase);
        await world.Db(async db =>
        {
            var session = await db.AuctionSessions.SingleAsync(s => s.OwnerId == id);
            var floor = AuctionFloor.FromJson(session.FloorJson);
            floor.OpensUtc = DateTime.UtcNow.AddSeconds(-1);
            floor.NextNpcUtc = DateTime.UtcNow.AddMinutes(5);
            session.FloorJson = floor.ToJson();
            return await db.SaveChangesAsync();
        });
        Assert.Equal(HttpStatusCode.OK, (await Bid(alice, 400_000, "grand-001", grand: true)).StatusCode);
        await world.Db(async db =>
        {
            var session = await db.AuctionSessions.SingleAsync(s => s.OwnerId == id);
            var floor = AuctionFloor.FromJson(session.FloorJson);
            floor.EndsUtc = DateTime.UtcNow.AddSeconds(-1);
            session.FloorJson = floor.ToJson();
            session.EndsAtUtc = floor.EndsUtc;
            await db.SaveChangesAsync();
            // She quit the game: the clock ends the session for her.
            await TvEconomyEndpoints.TickAuctions(db);
            return 0;
        });
        var over = (await Hall(alice, true))!;
        Assert.Equal("idle", over.Phase);
        Assert.True(over.LastResult is { YouWon: true, Price: 400_000 });
        Assert.Equal(500_000, await world.Money(id));
        var area = Assert.Single((await alice.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!.LandAreas);
        Assert.Equal("grand-001", area.LotId);
        Assert.Empty((await bob.GetFromJsonAsync<AuctionHistory>("/api/auction-hall/history"))!.Rows);
    }
}
