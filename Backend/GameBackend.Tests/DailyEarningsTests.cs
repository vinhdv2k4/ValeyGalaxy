using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>The TV leaderboard ranks the gold earned today (Vietnam day); the midnight prizes pay on that day's tally.</summary>
[Collection("Database")]
public sealed class DailyEarningsTests
{
    [Fact]
    public void LedgerRollsOverAndKeepsTheDayBefore()
    {
        var day = new DateOnly(2026, 12, 5);
        var ledger = new DailyEarnings();
        ledger.Add(300, day);
        ledger.Add(200, day);
        Assert.Equal(500, ledger.ScoreFor(day));
        ledger.Deduct(800, day);
        Assert.Equal(0, ledger.ScoreFor(day)); // never below 0
        ledger.Add(400, day);

        ledger.Add(50, day.AddDays(1));
        Assert.Equal(50, ledger.ScoreFor(day.AddDays(1)));
        Assert.Equal(400, ledger.ScoreFor(day)); // the previous day still counts for its prizes
        Assert.Equal(0, ledger.ScoreFor(day.AddDays(2)));

        ledger.Add(long.MaxValue, day.AddDays(1));
        Assert.Equal(long.MaxValue, ledger.ScoreFor(day.AddDays(1))); // clamped, no overflow
    }

    [Fact]
    public async Task EarningTodayRanksAndMidnightResetsTheBoard()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-daily-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "daily.db"),
                "DailyEarningsTestsSecret_2026_LongEnough!");
            async Task<HttpClient> Farmer(string name)
            {
                var client = factory.CreateClient();
                var register = await client.PostAsJsonAsync("/api/auth/register",
                    new RegisterRequest(name.ToLowerInvariant(), name.ToLowerInvariant() + "@example.com", "Password123!", "Password123!"));
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                    (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
                (await client.PutAsJsonAsync("/api/farmer",
                    new FarmerDto(name, name + " Farm", "Rain", 0, 0, 0, 0, 0, 1, 0, 0, 0))).EnsureSuccessStatusCode();
                (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
                return client;
            }
            using var alice = await Farmer("Alice");
            using var bob = await Farmer("Bob");

            Guid aliceId, bobId;
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                aliceId = db.Users.Single(u => u.Username == "alice").Id;
                bobId = db.Users.Single(u => u.Username == "bob").Id;
                // Bob has earned a fortune over time but nothing today; Alice brings parsnips to Pierre.
                await db.PlayerStates.Where(p => p.UserId == bobId).ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.TotalEarnings, 1_000_000L));
                await db.PlayerStates.Where(p => p.UserId == aliceId).ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.GameDay, 2)
                    .SetProperty(p => p.InventoryJson, JsonSerializer.Serialize(new[]
                        { new StackEntry { Slot = 0, ItemId = "parsnip", Amount = 3 } })));
            }

            (await alice.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(5.5f, -15.5f, 1, 0, "SeedShop"))).EnsureSuccessStatusCode();
            using (var sell = await alice.PostAsJsonAsync("/api/game/sell",
                new SellRequest(Guid.NewGuid(), 0, "parsnip", 2, "Pierre")))
                Assert.True(sell.IsSuccessStatusCode, await sell.Content.ReadAsStringAsync());

            async Task<JsonElement> Board() =>
                (await bob.GetFromJsonAsync<JsonElement>("/api/tv/leaderboard")).GetProperty("entries");
            var board = await Board();
            Assert.Equal("Alice", board[0].GetProperty("farmerName").GetString());
            Assert.Equal(70, board[0].GetProperty("score").GetInt64());
            Assert.Equal(1, board[0].GetProperty("rank").GetInt32());
            Assert.Equal(0, board[1].GetProperty("score").GetInt64()); // lifetime earnings do not count
            Assert.Equal(1_000_000, board[1].GetProperty("totalEarnings").GetInt64());
            using (var scope = factory.Services.CreateScope())
            {
                var ranks = await TvEconomyEndpoints.RanksForDay(scope.ServiceProvider.GetRequiredService<GameDb>(),
                    DailyEarnings.Today());
                Assert.Equal(1, ranks[aliceId]);
                Assert.False(ranks.ContainsKey(bobId)); // nothing earned today: no name-tag rank
            }

            // Midnight passes: the sale now belongs to yesterday, so the live board is back to 0.
            var yesterday = DailyEarnings.Today().AddDays(-1);
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                await db.PlayerStates.Where(p => p.UserId == aliceId).ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.TodayKey, DailyEarnings.Key(yesterday)));
            }
            board = await Board();
            Assert.All(board.EnumerateArray(), entry => Assert.Equal(0, entry.GetProperty("score").GetInt64()));

            // A sale right after midnight, before yesterday is settled, keeps yesterday's tally for the prizes.
            using (var sell = await alice.PostAsJsonAsync("/api/game/sell",
                new SellRequest(Guid.NewGuid(), 0, "parsnip", 1, "Pierre")))
                Assert.True(sell.IsSuccessStatusCode, await sell.Content.ReadAsStringAsync());
            Assert.Equal(35, (await Board())[0].GetProperty("score").GetInt64());
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var state = await db.PlayerStates.AsNoTracking().SingleAsync(p => p.UserId == aliceId);
                Assert.Equal((DailyEarnings.Key(yesterday), 70L), (state.PrevKey, state.PrevEarnings));
                Assert.Equal(105, state.TotalEarnings);
                Assert.Equal(1, await LeaderRewards.Settle(db, yesterday)); // only Alice earned something
                var grant = await db.LeaderRewardGrants.AsNoTracking().SingleAsync();
                Assert.Equal((aliceId, 1), (grant.UserId, grant.Rank));
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch { }
        }
    }
}
