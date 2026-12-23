using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>What counts as a season's revenue, what its milestones pay, and how finished seasons are ranked.</summary>
[Collection("Database")]
public sealed class SeasonRankingTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "doan-season-" + Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Program> factory;

    public SeasonRankingTests()
    {
        Directory.CreateDirectory(directory);
        factory = DatabaseTestServer.Create(Path.Combine(directory, "season.db"), "SeasonRankingTestsSecret_2026_LongEnough!");
    }

    public void Dispose()
    {
        factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(directory, true); } catch { }
    }

    private async Task<HttpClient> Farmer(string name)
    {
        var client = factory.CreateClient();
        var register = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(name.ToLowerInvariant(), name.ToLowerInvariant() + "@example.com", "Password123!", "Password123!"));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
        (await client.PutAsJsonAsync("/api/farmer", new FarmerDto(name, name + " Farm", "Rain", 0, 0, 0, 0, 0, 1, 0, 0, 0))).EnsureSuccessStatusCode();
        (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
        return client;
    }

    private async Task<T> Db<T>(Func<GameDb, Task<T>> use)
    {
        using var scope = factory.Services.CreateScope();
        return await use(scope.ServiceProvider.GetRequiredService<GameDb>());
    }

    private Task<Guid> Id(string name) => Db(db => db.Users.Where(user => user.Username == name).Select(user => user.Id).SingleAsync());

    private Task Edit(string name, Action<PlayerState, PlayerProgress> change) => Db(async db =>
    {
        var id = await db.Users.Where(user => user.Username == name).Select(user => user.Id).SingleAsync();
        var state = await db.PlayerStates.SingleAsync(state => state.UserId == id);
        var progress = JsonSerializer.Deserialize<PlayerProgress>(state.ProgressJson) ?? new();
        change(state, progress);
        state.ProgressJson = JsonSerializer.Serialize(progress);
        return await db.SaveChangesAsync();
    });

    private static string Bag(params (string Id, int Amount)[] items) => JsonSerializer.Serialize(
        items.Select((item, slot) => new StackEntry { Slot = slot, ItemId = item.Id, Amount = item.Amount }));

    private static async Task<GameSnapshot> Ok(Task<HttpResponseMessage> call)
    {
        using var response = await call;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
    }

    private static Task<GameSnapshot> Sleep(HttpClient client, int day) =>
        Ok(client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day)));

    private static async Task<SeasonBoardResponse> Board(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<SeasonBoardResponse>("/api/tv/leaderboard" + query))!;

    [Fact]
    public void ResultsWaitForTheNextOfTheThreeHours()
    {
        DateTime Vietnam(int day, int hour, int minute = 0) => new DateTime(2026, 12, day, hour, minute, 0, DateTimeKind.Utc) - LeaderRewards.VietnamOffset;
        Assert.Equal(Vietnam(23, 8), SeasonRanking.PeriodEnd(Vietnam(23, 0)));
        Assert.Equal(Vietnam(23, 8), SeasonRanking.PeriodEnd(Vietnam(23, 7, 59)));
        Assert.Equal(Vietnam(23, 16), SeasonRanking.PeriodEnd(Vietnam(23, 8)));
        Assert.Equal(Vietnam(24, 0), SeasonRanking.PeriodEnd(Vietnam(23, 16)));
        Assert.Equal(DateTimeKind.Utc, SeasonRanking.PeriodEnd(Vietnam(23, 16)).Kind);
    }

    [Fact]
    public void MilestonesGrowWithTheLeague()
    {
        Assert.Equal([4000, 10000, 20000, 40000], SeasonRanking.TiersOf(0, 1));
        Assert.Equal([20000, 50000, 100000, 180000], SeasonRanking.TiersOf(1, 2));
        Assert.Equal([75000, 175000, 350000, 600000], SeasonRanking.TiersOf(2, 3));
        Assert.Equal((0, 1, 2, 4), (SeasonRanking.TierFor(3999, 0, 1), SeasonRanking.TierFor(4000, 0, 1),
            SeasonRanking.TierFor(19999, 0, 1), SeasonRanking.TierFor(1_000_000, 0, 1)));
        Assert.Equal((1, 2, 3, 3), (SeasonRanking.LeagueOf(1), SeasonRanking.LeagueOf(2), SeasonRanking.LeagueOf(3), SeasonRanking.LeagueOf(9)));
    }

    [Fact]
    public void FirstPlaceAloneIsRewardedOnAShortBoard()
    {
        List<SeasonResult> Of(params long[] revenues) => revenues.Select(value => new SeasonResult { Revenue = value }).ToList();
        var few = Of(300, 900, 0, 500, 100);
        SeasonRanking.Rank(few);
        Assert.Equal([3, 1, 0, 2, 4], few.Select(result => result.Rank));
        Assert.Equal([0, 50, 0, 0, 0], few.Select(result => result.RentDiscount));
        var full = Of(500, 400, 400, 200, 100);
        SeasonRanking.Rank(full);
        Assert.Equal([1, 2, 2, 4, 5], full.Select(result => result.Rank));
        Assert.Equal([50, 30, 30, 0, 0], full.Select(result => result.RentDiscount));
    }

    [Fact]
    public async Task OnlyWhatTheFarmGrewCountsAndBuyingItBackTakesItOff()
    {
        using var alice = await Farmer("Alice");
        await Edit("alice", (state, progress) =>
        {
            state.GameDay = 2;
            state.InventoryJson = Bag(("parsnip", 10), ("object_348", 1));
            progress.HomeGrown[24] = 6;
        });
        (await alice.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(5.5f, -15.5f, 1, 0, "SeedShop"))).EnsureSuccessStatusCode();
        string visit = Guid.NewGuid().ToString("N");
        // Four from the farm; six more, of which only two are the farm's own.
        await Ok(alice.PostAsJsonAsync("/api/game/sell", new SellRequest(Guid.NewGuid(), 0, "parsnip", 4, "Pierre") { Visit = visit }));
        Assert.Equal(140, (await Board(alice)).Mine.Revenue);
        await Ok(alice.PostAsJsonAsync("/api/game/sell", new SellRequest(Guid.NewGuid(), 0, "parsnip", 6, "Pierre") { Visit = visit }));
        Assert.Equal(210, (await Board(alice)).Mine.Revenue);
        // All ten come back: the season forgets them, and they count again only as the six they were.
        await Ok(alice.PostAsJsonAsync("/api/game/buy", new BuyRequest(Guid.NewGuid(), "parsnip", 10, "Pierre") { Visit = visit, BuyBack = true }));
        Assert.Equal(0, (await Board(alice)).Mine.Revenue);
        await Ok(alice.PostAsJsonAsync("/api/game/sell", new SellRequest(Guid.NewGuid(), 0, "parsnip", 10, "Pierre") { Visit = visit }));
        Assert.Equal(210, (await Board(alice)).Mine.Revenue);
    }

    [Fact]
    public async Task HarvestedCropsShippedOvernightMakeTheRevenue()
    {
        using var alice = await Farmer("Alice");
        var id = await Id("alice");
        await Edit("alice", (state, _) => { state.GameDay = 5; state.InventoryJson = Bag(("parsnip", 3)); });
        await Db(async db =>
        {
            db.FarmCropStates.Add(new FarmCropState { UserId = id, TileX = 60, TileY = 20, SeedItemId = "seeds_parsnip",
                HarvestItemId = "parsnip", DaysToGrow = 4, GrowthDays = 4, ReadyGameDay = 5, ReadyUtc = DateTime.UtcNow });
            return await db.SaveChangesAsync();
        });
        (await alice.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(60.5f, -20.5f, 0, 1, "Farm"))).EnsureSuccessStatusCode();
        await Ok(alice.PostAsJsonAsync("/api/game/farm/harvest", new HarvestFarmCropRequest(Guid.NewGuid(), 60, 20)));
        var grown = await Db(async db => JsonSerializer.Deserialize<PlayerProgress>((await db.PlayerStates.SingleAsync(s => s.UserId == id)).ProgressJson)!.HomeGrown);
        int own = grown[24];
        Assert.InRange(own, 1, 3);
        await Edit("alice", (state, _) => state.ShippingJson = JsonSerializer.Serialize(new[] { new ShippingEntry("parsnip", 10, 30) }));
        await Sleep(alice, 6);
        Assert.Equal(own * 30, (await Board(alice)).Mine.Revenue);
    }

    [Fact]
    public async Task TheLastNightPaysTheMilestoneAndStartsTheNextSeasonFromNothing()
    {
        using var alice = await Farmer("Alice");
        await Edit("alice", (state, progress) =>
        {
            state.GameDay = 28;
            state.Money = 1000;
            state.InventoryJson = "[]";
            state.ShippingJson = JsonSerializer.Serialize(new[] { new ShippingEntry("parsnip", 100, 30) });
            progress.HomeGrown[24] = 100;
            progress.SeasonRevenue = 7000;
        });
        // 7,000 and the 3,000 of the last night reach silver: 5% of 10,000g, and the day's rent of 300g is taken.
        var morning = await Sleep(alice, 29);
        Assert.Equal(1000 + 3000 + 500 - 300, morning.Money);
        Assert.Contains(morning.DaySummary!.Lines, line => line is { Reason: "season_reward", Amount: 500 });
        var board = await Board(alice);
        Assert.Equal(new SeasonStanding(1, 1, 1, 0, 0, 10000, 0), board.Mine);
        var seeds = Assert.Single((await alice.GetFromJsonAsync<LeaderRewardList>("/api/game/leader-rewards"))!.Rewards);
        Assert.Equal(new LeaderRewardItem("object_486", 5), Assert.Single(seeds.Items));
        Assert.Contains((await Ok(alice.PostAsJsonAsync("/api/game/leader-rewards/claim", new ClaimLeaderRewardsRequest(Guid.NewGuid())))).Inventory,
            stack => stack is { ItemId: "object_486", Amount: 5 });
        Assert.Contains("mốc Bạc", Assert.Single((await alice.GetFromJsonAsync<PlayerNoticeList>("/api/notices"))!.Notices).Body);

        var spring = await Board(alice, "?season=0&view=open");
        var entry = Assert.Single(spring.Entries);
        Assert.Equal((1, "Alice", 1, 10000L, 2, true), (entry.Rank, entry.FarmerName, entry.Year, entry.Revenue, entry.Tier, entry.You));

        // The same night again (an admin going back a day) pays nothing more.
        await Edit("alice", (state, progress) => { state.GameDay = 28; (progress.RevenueSeason, progress.SeasonRevenue) = (0, 50000); });
        Assert.Equal(morning.Money - 300, (await Sleep(alice, 29)).Money);
        Assert.Equal(10000, Assert.Single((await Board(alice, "?season=0")).Entries).Revenue);
    }

    [Fact]
    public async Task APeriodIsRankedOnceAndItsWinnerPaysLessRentOnce()
    {
        using var alice = await Farmer("Alice");
        using var bob = await Farmer("Bob");
        Guid aliceId = await Id("alice"), bobId = await Id("bob");
        var finished = new DateTime(2026, 12, 20, 2, 0, 0, DateTimeKind.Utc); // 9:00 in Vietnam: ranked at 16:00
        SeasonResult Result(Guid user, long revenue, int season = 0, int league = 1, DateTime? at = null) => new()
            { Id = Guid.NewGuid(), UserId = user, Year = league, Season = season, League = league, Revenue = revenue, Tier = revenue >= 40000 ? 4 : 0, FinishedUtc = at ?? finished };
        await Db(async db =>
        {
            db.SeasonResults.AddRange(Result(aliceId, 45000), Result(bobId, 50000), Result(bobId, 9000, season: 1, league: 2));
            return await db.SaveChangesAsync();
        });
        Assert.Equal(0, await Db(db => SeasonRanking.Settle(db, finished.AddHours(6).AddMinutes(59))));
        Assert.Equal(3, await Db(db => SeasonRanking.Settle(db, finished.AddHours(7))));
        Assert.Equal(0, await Db(db => SeasonRanking.Settle(db, finished.AddHours(30))));

        var last = await Board(alice, "?season=0&league=1&view=last");
        Assert.Equal([("Bob", 1), ("Alice", 2)], last.Entries.Select(entry => (entry.FarmerName, entry.Rank)));
        Assert.Equal(2, last.Entrants);
        Assert.Empty((await Board(alice, "?season=0&league=1&view=open")).Entries);
        Assert.Equal("Bob", Assert.Single((await Board(alice, "?season=1&league=2&view=best")).Entries).FarmerName);
        Assert.Equal(2, (await bob.GetFromJsonAsync<PlayerNoticeList>("/api/notices"))!.Notices.Length);

        // Two firsts do not add up: one bill at half price, the next one full again.
        Assert.Equal(50, (await Board(bob)).Mine.RentDiscount);
        await Db(db => db.PlayerStates.ExecuteUpdateAsync(set => set.SetProperty(s => s.GameDay, 7).SetProperty(s => s.Money, 1000L)));
        var cheap = await Sleep(bob, 8);
        Assert.Equal(new RentCharge(8, 150, 150, 0, 50), cheap.RentCharge);
        Assert.Equal(850, cheap.Money);
        Assert.Equal(700, (await Sleep(alice, 8)).Money);
        Assert.Equal(0, (await Board(bob)).Mine.RentDiscount);
        await Db(db => db.PlayerStates.ExecuteUpdateAsync(set => set.SetProperty(s => s.GameDay, 14)));
        Assert.Equal(550, (await Sleep(bob, 15)).Money);

        // Name tags: the winner's place, and the title of a diamond season for both.
        await Db(db => db.SeasonResults.ExecuteUpdateAsync(set => set.SetProperty(r => r.SettledUtc, DateTime.UtcNow)));
        var tag = new WorldPlayerSyncRequest(10f, -10f, 0, 1, "Town");
        await bob.PostAsJsonAsync("/api/world/presence/sync", tag);
        var seen = await (await alice.PostAsJsonAsync("/api/world/presence/sync", tag)).Content.ReadFromJsonAsync<JsonElement>();
        var player = Assert.Single(seen.GetProperty("players").EnumerateArray());
        Assert.Equal((1, "Bàn Tay Mùa Xuân"), (player.GetProperty("rank").GetInt32(), player.GetProperty("title").GetString()));
        Assert.Equal((0, "Bàn Tay Mùa Xuân"), (seen.GetProperty("yourRank").GetInt32(), seen.GetProperty("yourTitle").GetString()));
        await alice.PostAsync("/api/world/presence/leave", null);
        await bob.PostAsync("/api/world/presence/leave", null);
    }

    [Fact]
    public void EveryRareSeedOfARewardIsAKnownItem()
    {
        var catalog = factory.Services.GetRequiredService<IItemCatalog>();
        foreach (string seed in SeasonRanking.Rules.SeedOfSeason) Assert.True(catalog.TryGet(seed, out var item) && item.Id == seed, seed);
    }
}
