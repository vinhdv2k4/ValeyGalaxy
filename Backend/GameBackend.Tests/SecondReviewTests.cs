using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Regressions found by the second review: bugs and performance (2026-12-06).</summary>
[Collection("Database")]
public sealed class SecondReviewTests
{
    private const string TestSecret = "SecondReviewTestsSecret_2026_MustBeLongEnough!!";

    private static async Task<(HttpClient Client, Guid UserId)> SignIn(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, string prefix)
    {
        var client = factory.CreateClient();
        string name = prefix + Guid.NewGuid().ToString("N")[..8];
        var registration = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(name, name + "@example.com", "Password123!", "Password123!"));
        registration.EnsureSuccessStatusCode();
        var account = await registration.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            account.GetProperty("token").GetString());
        await client.GetFromJsonAsync<JsonElement>("/api/game/state");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDb>();
        Guid userId = await db.Users.Where(u => u.Username == name).Select(u => u.Id).SingleAsync();
        return (client, userId);
    }

    private static string NewDirectory(string name)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-review2-" + name + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    [Fact]
    public async Task EndingTheDayForgetsOldRequestIdsClaimsAndFishingAttempts()
    {
        string directory = NewDirectory("housekeeping");
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "game.db"), TestSecret);
            var (client, userId) = await SignIn(factory, "keep_");
            var (_, otherId) = await SignIn(factory, "other_");
            var old = DateTime.UtcNow.AddDays(-3);
            var oldAttempt = Guid.NewGuid();
            var freshAttempt = Guid.NewGuid();
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                db.ProcessedGameRequests.Add(new ProcessedGameRequest { UserId = userId, RequestId = Guid.NewGuid(), CreatedUtc = old });
                db.ProcessedGameRequests.Add(new ProcessedGameRequest { UserId = otherId, RequestId = Guid.NewGuid(), CreatedUtc = old });
                db.ResourceClaims.Add(new ResourceClaim { UserId = userId, Day = "1", Location = "Farm", TileX = 1, TileY = 1, ItemId = "wood", Amount = 2 });
                db.ResourceClaims.Add(new ResourceClaim { UserId = otherId, Day = "1", Location = "Farm", TileX = 1, TileY = 1, ItemId = "wood", Amount = 2 });
                db.FishingAttempts.Add(new FishingAttempt { Id = oldAttempt, UserId = userId, FishItemId = "fish_145", Size = 5, StartedUtc = old });
                db.FishingTreasures.Add(new FishingTreasure { AttemptId = oldAttempt, UserId = userId });
                db.FishingAttempts.Add(new FishingAttempt { Id = freshAttempt, UserId = userId, FishItemId = "fish_145", Size = 5, StartedUtc = DateTime.UtcNow });
                await db.SaveChangesAsync();
            }
            var advance = Guid.NewGuid();
            (await client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(advance, 2))).EnsureSuccessStatusCode();
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                Assert.False(await db.ProcessedGameRequests.AnyAsync(r => r.UserId == userId && r.CreatedUtc < DateTime.UtcNow.AddDays(-1)));
                // Today's request id is kept, so a retried day advance is still answered once.
                Assert.True(await db.ProcessedGameRequests.AnyAsync(r => r.UserId == userId && r.RequestId == advance));
                Assert.False(await db.ResourceClaims.AnyAsync(c => c.UserId == userId));
                Assert.False(await db.FishingAttempts.AnyAsync(a => a.Id == oldAttempt));
                Assert.False(await db.FishingTreasures.AnyAsync(t => t.AttemptId == oldAttempt));
                Assert.True(await db.FishingAttempts.AnyAsync(a => a.Id == freshAttempt));
                // Other farmers' rows are left to their own nights.
                Assert.True(await db.ProcessedGameRequests.AnyAsync(r => r.UserId == otherId));
                Assert.True(await db.ResourceClaims.AnyAsync(c => c.UserId == otherId));
            }
            (await client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(advance, 2))).EnsureSuccessStatusCode();
            Assert.Equal(2, (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!.GameDay);
        }
        finally { try { Directory.Delete(directory, true); } catch (IOException) { } }
    }

    [Fact]
    public async Task ManyFarmersWritingAtOnceAllSucceedOnSqlite()
    {
        string directory = NewDirectory("concurrent");
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "game.db"), TestSecret);
            var players = new List<HttpClient>();
            for (int i = 0; i < 6; i++) players.Add((await SignIn(factory, "busy" + i + "_")).Client);
            var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
            await Task.WhenAll(players.Select(client => Task.Run(async () =>
            {
                for (int n = 0; n < 15; n++)
                {
                    using var swap = await client.PostAsJsonAsync("/api/game/inventory/swap", new SwapSlotsRequest(Guid.NewGuid(), 0, 1));
                    if (!swap.IsSuccessStatusCode) failures.Add("swap " + (int)swap.StatusCode);
                    using var beat = await client.PostAsync("/api/presence/heartbeat", null);
                    if (!beat.IsSuccessStatusCode) failures.Add("heartbeat " + (int)beat.StatusCode);
                    using var session = await client.PostAsJsonAsync("/api/game/session",
                        new PlayerSession(1, "Farm", 1f, 1f, 0f, 1f, 600 + n, 270, 100));
                    if (!session.IsSuccessStatusCode) failures.Add("session " + (int)session.StatusCode);
                }
            })));
            Assert.Empty(failures);
        }
        finally { try { Directory.Delete(directory, true); } catch (IOException) { } }
    }

    [Fact]
    public async Task BarterTakesTheTradeItemInAnyQuality()
    {
        string directory = NewDirectory("barter");
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "game.db"), TestSecret);
            var (client, userId) = await SignIn(factory, "barter_");
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var state = await db.PlayerStates.SingleAsync(s => s.UserId == userId);
                state.GameDay = 30;
                // Five of the trade item split over two qualities (Farmer.getItemCount counts both).
                state.InventoryJson = JsonSerializer.Serialize(new[]
                {
                    new StackEntry { Slot = 0, ItemId = "object_749@1", Amount = 3 },
                    new StackEntry { Slot = 1, ItemId = "object_749", Amount = 2 }
                });
                await db.SaveChangesAsync();
            }
            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(5.5f, -15.5f, 1, 0, "Desert"))).EnsureSuccessStatusCode();
            var stock = (await client.GetFromJsonAsync<ShopOfferList>("/api/game/shop/DesertTrader"))!;
            Assert.Equal(("object_749", 5), (stock.Offers.Single(o => o.ItemId == "object_275").TradeItem!,
                stock.Offers.Single(o => o.ItemId == "object_275").TradeAmount));
            using var barter = await client.PostAsJsonAsync("/api/game/buy", new BuyRequest(Guid.NewGuid(), "object_275", 1, "DesertTrader"));
            Assert.True(barter.IsSuccessStatusCode, await barter.Content.ReadAsStringAsync());
            var bag = (await barter.Content.ReadFromJsonAsync<GameSnapshot>())!.Inventory;
            Assert.DoesNotContain(bag, s => s.ItemId.StartsWith("object_749", StringComparison.Ordinal));
            Assert.Contains(bag, s => s.ItemId == "object_275");
        }
        finally { try { Directory.Delete(directory, true); } catch (IOException) { } }
    }
}
