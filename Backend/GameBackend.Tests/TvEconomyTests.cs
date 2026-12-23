using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

[Collection("Database")]
public sealed class TvEconomyTests
{
    [Fact]
    public async Task TvPrograms_RankUnlockLandAndSettleAnAuction()
    {
        var directory = Path.Combine(Path.GetTempPath(), "doan-tv-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var previousDatabase = Environment.GetEnvironmentVariable("GAME_DB_PATH");
        try
        {
            var database = Path.Combine(directory, "tv.db");
            Environment.SetEnvironmentVariable("GAME_DB_PATH", database);
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["GAME_DB_PATH"] = database,
                        ["SECURITY_HASH_SECRET"] = "TvEconomyTestsSecret_2026_MustBeLongEnough!"
                    }));
            });
            using var alice = factory.CreateClient();
            using var bob = factory.CreateClient();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            await Register(alice, "alice_" + suffix);
            await Register(bob, "bob_" + suffix);

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                Assert.Equal(Path.GetFullPath(database), Path.GetFullPath(db.Database.GetDbConnection().DataSource));
            }

            await CreateFarmer(alice, "Alice");
            var initial = await alice.GetFromJsonAsync<JsonElement>("/api/tv/leaderboard");
            // An account that never created a farmer is not playing, so it does not rank.
            var initialEntries = initial.GetProperty("entries");
            Assert.Equal("Alice", Assert.Single(initialEntries.EnumerateArray()).GetProperty("farmerName").GetString());
            await CreateFarmer(bob, "Bob");
            // Equal scores share a rank.
            var tied = (await alice.GetFromJsonAsync<JsonElement>("/api/tv/leaderboard")).GetProperty("entries");
            Assert.Equal(2, tied.GetArrayLength());
            Assert.All(tied.EnumerateArray(), entry => Assert.Equal(1, entry.GetProperty("rank").GetInt32()));

            async Task<TvLandResponse> Land() => (await alice.GetFromJsonAsync<TvLandResponse>("/api/tv/land"))!;
            var initialLand = await Land();
            Assert.Equal(300, initialLand.BaseFarmRentPrice);
            Assert.Equal(30, initialLand.FarmTileLimit);
            Assert.Equal(1, initialLand.AreasHeld);
            Assert.Equal(10, initialLand.MaxAreas);
            Task<HttpResponseMessage> Unlock(string lot, long? price = null, Guid? id = null) =>
                alice.PostAsJsonAsync("/api/tv/land/unlock", new TvUnlockRequest(id ?? Guid.NewGuid(), lot, price));
            Assert.Equal(HttpStatusCode.BadRequest, (await Unlock("small-001", 2000)).StatusCode);
            Assert.Equal(500, (await Land()).Money);

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                await db.PlayerStates.ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Money, 2300L));
            }
            // A stale price, an auction lot and an unknown lot take nothing.
            Assert.Equal(HttpStatusCode.Conflict, (await Unlock("small-001", 1)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Unlock("auction-001")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Unlock("rent-001")).StatusCode);
            Assert.Equal(2300, (await Land()).Money);
            var unlockId = Guid.NewGuid();
            using var unlocked = await Unlock("small-001", 2000, unlockId);
            unlocked.EnsureSuccessStatusCode();
            var first = (await unlocked.Content.ReadFromJsonAsync<TvLandResponse>())!;
            Assert.Equal(300, first.Money);
            Assert.Equal(2, first.AreasHeld);
            Assert.Equal(30, first.FarmTileLimit);
            Assert.Equal("Land_1", Assert.Single(first.Lots, lot => lot.Status == "owned").Location);
            Assert.Equal(HttpStatusCode.Conflict, (await Unlock("small-001", 2000, unlockId)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Unlock("small-001")).StatusCode);
            Assert.Equal(300, (await Land()).Money);
            await bob.GetFromJsonAsync<JsonElement>("/api/game/state");

            // Spending changes the wallet, while only gold earned today changes rank.
            string today = DailyEarnings.Key(DailyEarnings.Today());
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var aliceId = await db.Users.Where(u => u.Username == "alice_" + suffix)
                    .Select(u => u.Id).SingleAsync();
                var bobId = await db.Users.Where(u => u.Username == "bob_" + suffix)
                    .Select(u => u.Id).SingleAsync();
                await db.PlayerStates.Where(s => s.UserId == aliceId).ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.Money, 100L).SetProperty(s => s.TotalEarnings, 1000L)
                    .SetProperty(s => s.TodayKey, today).SetProperty(s => s.TodayEarnings, 1000L));
                await db.PlayerStates.Where(s => s.UserId == bobId).ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.Money, 900L).SetProperty(s => s.TotalEarnings, 900L)
                    .SetProperty(s => s.TodayKey, today).SetProperty(s => s.TodayEarnings, 900L));
            }
            var earnedLeaders = await alice.GetFromJsonAsync<JsonElement>("/api/tv/leaderboard");
            Assert.Equal("Alice",
                earnedLeaders.GetProperty("entries")[0].GetProperty("farmerName").GetString());
            Assert.Equal(1000, earnedLeaders.GetProperty("entries")[0].GetProperty("score").GetInt64());
            Assert.Equal(2, earnedLeaders.GetProperty("entries")[1].GetProperty("rank").GetInt32());

            // Farmers who meet in town see each other's leaderboard rank on their name tags.
            async Task<int> RankSeenBy(HttpClient viewer, string otherFarmer)
            {
                var seen = await (await viewer.PostAsJsonAsync("/api/world/presence/sync",
                    new WorldPlayerSyncRequest(10f, -10f, 0, 1, "Town"))).Content.ReadFromJsonAsync<JsonElement>();
                return seen.GetProperty("players").EnumerateArray()
                    .Single(p => p.GetProperty("name").GetString() == otherFarmer)
                    .GetProperty("rank").GetInt32();
            }
            (await bob.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(10f, -10f, 0, 1, "Town"))).EnsureSuccessStatusCode();
            Assert.Equal(2, await RankSeenBy(alice, "Bob"));
            Assert.Equal(1, await RankSeenBy(bob, "Alice"));
            // Each farmer also gets their own rank, for the tag above their own head.
            Assert.Equal(1, (await (await alice.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(10f, -10f, 0, 1, "Town"))).Content.ReadFromJsonAsync<JsonElement>())
                .GetProperty("yourRank").GetInt32());
            (await alice.PostAsync("/api/world/presence/leave", null)).EnsureSuccessStatusCode();
            (await bob.PostAsync("/api/world/presence/leave", null)).EnsureSuccessStatusCode();

            Guid dayEightRequest = Guid.Empty;
            for (int day = 2; day <= 8; day++)
            {
                var requestId = Guid.NewGuid();
                if (day == 8) dayEightRequest = requestId;
                Assert.Equal(HttpStatusCode.OK, (await alice.PostAsJsonAsync("/api/game/day/advance",
                    new AdvanceDayRequest(requestId, day))).StatusCode);
            }
            // The rent is taken overnight: Alice's 100g goes, and 200g stays owed.
            var due = await alice.GetFromJsonAsync<JsonElement>("/api/tv/land");
            Assert.Equal(0, due.GetProperty("money").GetInt64());
            Assert.Equal(200, due.GetProperty("rentDebt").GetInt64());
            var morning = (await alice.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
            Assert.Equal(new RentCharge(8, 300, 100, 200), morning.RentCharge);
            Assert.Equal(HttpStatusCode.OK, (await alice.PostAsJsonAsync("/api/game/day/advance",
                new AdvanceDayRequest(dayEightRequest, 8))).StatusCode);
            Assert.Equal(200, (await alice.GetFromJsonAsync<JsonElement>("/api/tv/land"))
                .GetProperty("rentDebt").GetInt64());
            // Unpaid rent no longer lowers the score: the board ranks gold earned today.
            var withDebt = await alice.GetFromJsonAsync<JsonElement>("/api/tv/leaderboard");
            Assert.Contains(withDebt.GetProperty("entries").EnumerateArray(), entry =>
                entry.GetProperty("farmerName").GetString() == "Alice" &&
                entry.GetProperty("score").GetInt64() == 1000L);
            Assert.Equal(HttpStatusCode.BadRequest, (await alice.PostAsJsonAsync("/api/tv/land/unlock",
                new TvUnlockRequest(Guid.NewGuid(), "small-002"))).StatusCode);
            var firstPayment = new FarmRentPaymentRequest(Guid.NewGuid());
            Assert.Equal(HttpStatusCode.BadRequest, (await alice.PostAsJsonAsync("/api/game/farm/pay-rent",
                firstPayment)).StatusCode);
            (await alice.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(68.5f, -16.5f, 0, 1, "Farm"))).EnsureSuccessStatusCode();
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                await db.PlayerStates.Where(s => s.TotalEarnings == 1000L)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Money, 50L));
            }
            var partial = await alice.PostAsJsonAsync("/api/game/farm/pay-rent", firstPayment);
            partial.EnsureSuccessStatusCode();
            var partialState = (await partial.Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.Equal(0, partialState.Money);
            Assert.Equal(150, partialState.RentDebt);
            var replayedPayment = await alice.PostAsJsonAsync("/api/game/farm/pay-rent", firstPayment);
            replayedPayment.EnsureSuccessStatusCode();
            Assert.Equal(150, (await replayedPayment.Content.ReadFromJsonAsync<GameSnapshot>())!.RentDebt);
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                await db.PlayerStates.Where(s => s.TotalEarnings == 1000L)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Money, 200L));
            }
            var payment = await alice.PostAsJsonAsync("/api/game/farm/pay-rent",
                new FarmRentPaymentRequest(Guid.NewGuid()));
            Assert.Equal(HttpStatusCode.OK, payment.StatusCode);
            Assert.Equal(0, (await payment.Content.ReadFromJsonAsync<JsonElement>())
                .GetProperty("rentDebt").GetInt64());
            var restored = await alice.GetFromJsonAsync<JsonElement>("/api/tv/leaderboard");
            Assert.Equal(1000, restored.GetProperty("entries")[0].GetProperty("score").GetInt64());

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                await db.PlayerStates.ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Money, 9000L));
            }
            // The live auction: the first look at the hall opens a session, and bids wait for Lewis.
            var gathering = await alice.GetFromJsonAsync<AuctionHallResponse>("/api/auction-hall");
            Assert.Equal("gathering", gathering!.Phase);
            Assert.Equal("auction-001", gathering.ParcelId);
            Assert.Equal(HttpStatusCode.BadRequest, (await alice.PostAsJsonAsync("/api/auction-hall/bid",
                new AuctionHallBidRequest(Guid.NewGuid(), "auction-001", 5000))).StatusCode);
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                await db.TvLandAuctions.ExecuteUpdateAsync(setters =>
                    setters.SetProperty(a => a.OpensAtUtc, DateTime.UtcNow.AddSeconds(-1))
                        .SetProperty(a => a.EndsAtUtc, DateTime.UtcNow.AddSeconds(29)));
            }
            var bidding = await alice.GetFromJsonAsync<AuctionHallResponse>("/api/auction-hall");
            Assert.Equal("bidding", bidding!.Phase);
            Assert.Equal(0, bidding.Calls);
            // Only farmers standing in the hall can raise a hand.
            Assert.Equal(HttpStatusCode.BadRequest, (await alice.PostAsJsonAsync("/api/auction-hall/bid",
                new AuctionHallBidRequest(Guid.NewGuid(), "auction-001", 5000))).StatusCode);
            foreach (var farmer in new[] { alice, bob })
                (await farmer.PostAsJsonAsync("/api/world/presence/sync",
                    new WorldPlayerSyncRequest(32.5f, -20.5f, 0, 1, TvEconomyEndpoints.AuctionHallLocation))).EnsureSuccessStatusCode();
            Assert.Equal(HttpStatusCode.OK, (await alice.PostAsJsonAsync("/api/auction-hall/bid",
                new AuctionHallBidRequest(Guid.NewGuid(), "auction-001", 5000))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await alice.PostAsJsonAsync("/api/auction-hall/bid",
                new AuctionHallBidRequest(Guid.NewGuid(), "auction-001", 5200))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await bob.PostAsJsonAsync("/api/auction-hall/bid",
                new AuctionHallBidRequest(Guid.NewGuid(), "auction-001", 5050))).StatusCode);
            using var raise = await bob.PostAsJsonAsync("/api/auction-hall/bid",
                new AuctionHallBidRequest(Guid.NewGuid(), "auction-001", 5200));
            Assert.Equal(HttpStatusCode.OK, raise.StatusCode);
            var raised = (await raise.Content.ReadFromJsonAsync<AuctionHallResponse>())!;
            Assert.True(raised.YouAreWinning);
            Assert.Equal("Bob", raised.HighestBidder);
            Assert.Equal(5300, raised.MinimumBid);
            // A new bid starts the three calls over.
            Assert.Equal(0, raised.Calls);
            Assert.InRange(raised.SecondsToNextCall, 9, 10.5);
            Assert.Equal(9000, (await alice.GetFromJsonAsync<JsonElement>("/api/tv/land"))
                .GetProperty("money").GetInt64());
            Assert.Equal(3800, (await bob.GetFromJsonAsync<JsonElement>("/api/tv/land"))
                .GetProperty("money").GetInt64());

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                await db.TvLandAuctions.ExecuteUpdateAsync(setters =>
                    setters.SetProperty(a => a.EndsAtUtc, DateTime.UtcNow.AddSeconds(5)));
            }
            Assert.Equal(2, (await bob.GetFromJsonAsync<AuctionHallResponse>("/api/auction-hall"))!.Calls);
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                await db.TvLandAuctions.ExecuteUpdateAsync(setters =>
                    setters.SetProperty(a => a.EndsAtUtc, DateTime.UtcNow.AddSeconds(-1)));
            }
            // Sold on the third call; the next plot's session starts gathering at once.
            var next = (await bob.GetFromJsonAsync<AuctionHallResponse>("/api/auction-hall"))!;
            Assert.Equal(2, next.Round);
            Assert.Equal("gathering", next.Phase);
            Assert.Equal("auction-002", next.ParcelId);
            Assert.NotNull(next.LastResult);
            Assert.True(next.LastResult!.Sold);
            Assert.True(next.LastResult.YouWon);
            Assert.Equal(5200, next.LastResult.Price);
            // The winner can go and work there at once; the others see whose it is.
            var bobLand = (await bob.GetFromJsonAsync<TvLandResponse>("/api/tv/land"))!;
            Assert.Equal("Land_1", Assert.Single(bobLand.Lots, lot => lot.Id == "auction-001" && lot.Status == "owned").Location);
            var bobArea = Assert.Single((await bob.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!.LandAreas);
            Assert.Equal(("Land_1", "auction-001", "Farm_Ranching"), (bobArea.Location, bobArea.LotId, bobArea.Map));
            Assert.Equal("Bob", Assert.Single((await Land()).Lots, lot => lot.Id == "auction-001" && lot.Status == "taken").Owner);
            var leaders = await alice.GetFromJsonAsync<JsonElement>("/api/tv/leaderboard");
            Assert.Equal("Alice", leaders.GetProperty("entries")[0].GetProperty("farmerName").GetString());
        }
        finally
        {
            Environment.SetEnvironmentVariable("GAME_DB_PATH", previousDatabase);
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch { }
        }
    }

    [Fact]
    public async Task FarmSoilLimitTracksRentDebtAndPreservesExistingCrops()
    {
        var directory = Path.Combine(Path.GetTempPath(), "doan-farm-land-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "farm.db"),
                "FarmLandTestsSecret_2026_MustBeLongEnough!");
            using var client = factory.CreateClient();
            var username = "farm_land_" + Guid.NewGuid().ToString("N")[..8];
            await Register(client, username);
            await client.GetFromJsonAsync<GameSnapshot>("/api/game/state");
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var user = await db.Users.SingleAsync(u => u.Username == username);
                var state = await db.PlayerStates.SingleAsync(s => s.UserId == user.Id);
                var progress = PlayerProgress.FromJson(state.ProgressJson);
                for (int x = 0; x < 29; x++)
                    progress.FarmSoil.Add(40 * 513 + x, new FarmSoilTile(x, 40));
                state.ProgressJson = JsonSerializer.Serialize(progress);
                state.Money = 1000;
                await db.SaveChangesAsync();
            }
            async Task Move(float x, float y)
            {
                (await client.PostAsJsonAsync("/api/world/presence/sync",
                    new WorldPlayerSyncRequest(x, y, 0, 1, "Farm"))).EnsureSuccessStatusCode();
            }
            Task<HttpResponseMessage> Soil(int x, int y, bool clear = false) =>
                client.PostAsJsonAsync("/api/game/farm/soil", new FarmSoilRequest(Guid.NewGuid(), x, y, clear));
            Task<HttpResponseMessage> Sow(int x, int y) =>
                client.PostAsJsonAsync("/api/game/farm/plant",
                    new PlantFarmCropRequest(Guid.NewGuid(), x, y, 6, "seeds_parsnip"));
            async Task<TvLandResponse> Land() => (await client.GetFromJsonAsync<TvLandResponse>("/api/tv/land"))!;

            await Move(5.5f, -5.5f);
            Assert.Equal(30, (await Land()).FarmTileLimit);
            Assert.Equal(HttpStatusCode.BadRequest, (await Sow(5, 5)).StatusCode);
            (await Soil(5, 5)).EnsureSuccessStatusCode();
            Assert.Equal(HttpStatusCode.BadRequest, (await Soil(6, 5)).StatusCode);
            Assert.Equal(30, (await Land()).FarmTilesUsed);

            (await client.PostAsJsonAsync("/api/game/farm/water",
                new WaterFarmCropRequest(Guid.NewGuid(), 5, 5))).EnsureSuccessStatusCode();
            var saved = (await client.GetFromJsonAsync<FarmCropListResponse>("/api/game/farm/crops"))!;
            Assert.True(Assert.Single(saved.Soil, tile => tile.TileX == 5 && tile.TileY == 5).IsWatered);
            (await Sow(5, 5)).EnsureSuccessStatusCode();
            Assert.Equal(30, (await Land()).FarmTilesUsed);

            // A parcel rented before the areas existed still counts until it runs out.
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var user = await db.Users.SingleAsync(u => u.Username == username);
                db.TvLandHoldings.Add(new TvLandHolding { Id = Guid.NewGuid(), OwnerId = user.Id, ParcelId = "rent-001",
                    Name = "Lô cũ", ExpiresAtUtc = DateTime.UtcNow.AddDays(1) });
                await db.SaveChangesAsync();
            }
            Assert.True((await Land()).FarmTileLimit > 30);
            (await Soil(6, 5)).EnsureSuccessStatusCode();
            using (var scope = factory.Services.CreateScope())
                await scope.ServiceProvider.GetRequiredService<GameDb>().TvLandHoldings.ExecuteDeleteAsync();

            Assert.Equal(30, (await Land()).FarmTileLimit);
            Assert.Equal(31, (await Land()).FarmTilesUsed);
            Assert.Equal(HttpStatusCode.BadRequest, (await Sow(6, 5)).StatusCode);
            (await Soil(6, 5, clear: true)).EnsureSuccessStatusCode();
            var remaining = (await client.GetFromJsonAsync<FarmCropListResponse>("/api/game/farm/crops"))!;
            Assert.True(Assert.Single(remaining.Crops).IsWatered);
            Assert.Equal(30, (await Land()).FarmTilesUsed);

            // A farmer with no gold overnight keeps the rent as debt, which blocks new soil.
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var user = await db.Users.SingleAsync(u => u.Username == username);
                await db.PlayerStates.Where(s => s.UserId == user.Id)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Money, 0L));
            }
            for (int day = 2; day <= 8; day++)
                (await client.PostAsJsonAsync("/api/game/day/advance",
                    new AdvanceDayRequest(Guid.NewGuid(), day))).EnsureSuccessStatusCode();
            await Move(5.5f, -5.5f);
            Assert.Equal(300, (await Land()).RentDebt);
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var user = await db.Users.SingleAsync(u => u.Username == username);
                await db.PlayerStates.Where(s => s.UserId == user.Id)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Money, 1000L));
            }
            var weather = (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!.Weather!;
            if (!DailyEvents.FarmWeather.IsRain(weather.Today))
                (await client.PostAsJsonAsync("/api/game/farm/water",
                    new WaterFarmCropRequest(Guid.NewGuid(), 5, 5))).EnsureSuccessStatusCode();
            await Move(0.5f, -40.5f);
            Assert.Equal(HttpStatusCode.BadRequest, (await Sow(0, 40)).StatusCode);
            (await Soil(0, 40, clear: true)).EnsureSuccessStatusCode();
            Assert.Equal(HttpStatusCode.BadRequest, (await Soil(0, 40)).StatusCode);
            await Move(68.5f, -16.5f);
            (await client.PostAsJsonAsync("/api/game/farm/pay-rent", new FarmRentPaymentRequest(Guid.NewGuid())))
                .EnsureSuccessStatusCode();
            await Move(0.5f, -40.5f);
            (await Soil(0, 40)).EnsureSuccessStatusCode();
            (await Sow(0, 40)).EnsureSuccessStatusCode();
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch { }
        }
    }

    private static async Task CreateFarmer(HttpClient client, string name)
    {
        var response = await client.PutAsJsonAsync("/api/farmer",
            new FarmerDto(name, name + " Farm", "Rain", 0, 0, 0, 0, 0, 1, 0, 0, 0));
        response.EnsureSuccessStatusCode();
    }

    private static async Task Register(HttpClient client, string username)
    {
        var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(
            username, username + "@example.com", "Password123!", "Password123!"));
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            json.GetProperty("token").GetString());
    }
}
