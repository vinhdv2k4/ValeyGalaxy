using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>The gold earned on each real (Vietnam) day is kept with the farmer.</summary>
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
    public async Task SalesCountForTheDayTheyWereMadeOn()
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

            Guid aliceId;
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                aliceId = db.Users.Single(u => u.Username == "alice").Id;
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

            // Midnight passes: the sale now belongs to yesterday, and the next one opens a new tally.
            var yesterday = DailyEarnings.Today().AddDays(-1);
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                await db.PlayerStates.Where(p => p.UserId == aliceId).ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.TodayKey, DailyEarnings.Key(yesterday)));
            }
            using (var sell = await alice.PostAsJsonAsync("/api/game/sell",
                new SellRequest(Guid.NewGuid(), 0, "parsnip", 1, "Pierre")))
                Assert.True(sell.IsSuccessStatusCode, await sell.Content.ReadAsStringAsync());
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var state = await db.PlayerStates.AsNoTracking().SingleAsync(p => p.UserId == aliceId);
                Assert.Equal((DailyEarnings.Key(yesterday), 70L), (state.PrevKey, state.PrevEarnings));
                Assert.Equal(35, state.TodayEarnings);
                Assert.Equal(105, state.TotalEarnings);
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch { }
        }
    }
}
