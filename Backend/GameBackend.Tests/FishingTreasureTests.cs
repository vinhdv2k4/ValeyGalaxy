using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Fishing treasure chests: FishingRod.baseChanceForTreasure and openTreasureMenuEndFunction.</summary>
[Collection("Database")]
public sealed class FishingTreasureTests
{
    private static readonly HashSet<int> None = [];
    private readonly StardewFishingTreasureRules rules = new();

    [Fact]
    public void ChestsNeedTwoKindsOfFishAndThePirateDoublesTheChance()
    {
        Assert.Equal(0, rules.TreasureChance(new(1, None)));
        Assert.Equal(0.15, rules.TreasureChance(new(2, None)), 3);
        Assert.Equal(0.30, rules.TreasureChance(new(2, new HashSet<int> { 9 })), 3);
    }

    [Fact]
    public void LootFollowsDistanceAndNeverRepeatsUniqueWeapons()
    {
        var owned = new HashSet<int> { 14, 51 };
        for (int seed = 0; seed < 3000; seed++)
        {
            var near = rules.RollLoot(new(0, 10, 1, false, None), new SeededRandomSource(seed));
            Assert.NotEmpty(near);
            Assert.All(near, loot => Assert.True(loot.Amount > 0));
            // Gold and iridium ore, and the best geodes, only come from far out.
            Assert.DoesNotContain(near, loot => loot.Kind == TreasureLootKind.Object && loot.Index is 384 or 386 or 537);

            var far = rules.RollLoot(new(5, 10, 1, false, owned), new SeededRandomSource(seed));
            Assert.DoesNotContain(far, loot => loot.Kind == TreasureLootKind.Weapon);
        }
    }

    [Fact]
    public void BeginnersGetBaitInsteadOfGemsAndRareFinds()
    {
        for (int seed = 0; seed < 2000; seed++)
        {
            var loot = rules.RollLoot(new(5, 0, 1, false, None), new SeededRandomSource(seed));
            Assert.DoesNotContain(loot, item => item.Kind != TreasureLootKind.Object ||
                item.Index is 60 or 62 or 64 or 66 or 68 or 70 or 82 or 84 or 86 or 74);
        }
    }

    [Fact]
    public async Task ChestIsDecidedByTheServerAndOpensOnce()
    {
        var chest = new FixedTreasureRules(1, [new(TreasureLootKind.Object, 388, 5), new(TreasureLootKind.Object, 72, 1)]);
        await WithServer(chest, async (factory, client) =>
        {
            var attempt = await StartFishing(factory, client);
            Assert.True(attempt.Treasure);

            using var open = await OpenChest(client, attempt.AttemptId);
            Assert.True(open.IsSuccessStatusCode, await open.Content.ReadAsStringAsync());
            var snapshot = (await open.Content.ReadFromJsonAsync<GameSnapshot>())!;
            var items = snapshot.FishingTreasure!.Items;
            Assert.Contains(items, item => item.ItemId == "wood" && item.Amount == 5);
            Assert.Contains(items, item => item.ItemId == "object_72" && item.Amount == 1);

            // openTreasureMenuEndFunction: the stacks wait in the menu, which only gives and is gone once empty.
            var box = snapshot.Chests.Single(c => c.Location == "FishingTreasure");
            Assert.Equal(["wood", "object_72"], box.Slots.Select(stack => stack.ItemId));
            Assert.DoesNotContain(snapshot.Inventory, stack => stack.ItemId == "object_72");
            string id = box.Id.ToString();
            foreach (string action in new[] { "organize", "fill-stacks" })
                Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/game/chests/" + action, new ChestRequest(Guid.NewGuid(), id))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/game/chests/quick-move",
                new ChestQuickMoveRequest(Guid.NewGuid(), id, false, 0, 0))).StatusCode);
            var take = new ChestQuickMoveRequest(Guid.NewGuid(), id, true, 1, 0);
            for (int sent = 0; sent < 2; sent++) // the same request twice gives the diamond once
                snapshot = (await (await client.PostAsJsonAsync("/api/game/chests/quick-move", take)).Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.Equal(1, snapshot.Inventory.Where(stack => stack.ItemId == "object_72").Sum(stack => stack.Amount));

            // Closed with the wood still in it: the wood lies on the ground, and the chest is gone.
            snapshot = (await (await client.PostAsJsonAsync("/api/game/chests/leave", new ChestRequest(Guid.NewGuid(), id))).Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.DoesNotContain(snapshot.Chests, c => c.Location == "FishingTreasure");
            using (var scope = factory.Services.CreateScope())
            {
                var saved = PlayerProgress.FromJson(await scope.ServiceProvider.GetRequiredService<GameDb>().PlayerStates.Select(s => s.ProgressJson).SingleAsync());
                Assert.Contains("wood", JsonSerializer.Serialize(saved));
            }

            Assert.Equal(HttpStatusCode.BadRequest, (await OpenChest(client, attempt.AttemptId)).StatusCode);
        });
    }

    [Fact]
    public async Task AttemptsWithoutAChestCannotOpenOne()
    {
        await WithServer(new FixedTreasureRules(0, []), async (factory, client) =>
        {
            var attempt = await StartFishing(factory, client);
            Assert.False(attempt.Treasure);
            Assert.Equal(HttpStatusCode.BadRequest, (await OpenChest(client, attempt.AttemptId)).StatusCode);
        });
    }

    private static Task<HttpResponseMessage> OpenChest(HttpClient client, Guid attemptId) =>
        client.PostAsJsonAsync("/api/game/fish/treasure", new FishingTreasureRequest(Guid.NewGuid(), attemptId, 3));

    /// <summary>Gives the farmer a rod, hooks a fish and ages the attempt past the minimum reel time.</summary>
    private static async Task<FishingAttemptResponse> StartFishing(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, HttpClient client)
    {
        (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode(); // creates the saved state
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            string inventory = JsonSerializer.Serialize(new StackEntry[] { new() { Slot = 0, ItemId = "fishing_rod", Amount = 1 } });
            await db.PlayerStates.ExecuteUpdateAsync(setters => setters.SetProperty(s => s.InventoryJson, inventory));
        }
        (await client.PostAsJsonAsync("/api/world/presence/sync",
            new WorldPlayerSyncRequest(30.5f, -30.5f, 0, 1, "Beach"))).EnsureSuccessStatusCode();
        using var start = await client.PostAsJsonAsync("/api/game/fish/start",
            new StartFishingRequest("Beach", 30, 33, 2, 600));
        Assert.True(start.IsSuccessStatusCode, await start.Content.ReadAsStringAsync());
        var attempt = (await start.Content.ReadFromJsonAsync<FishingAttemptResponse>())!;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            var started = DateTime.UtcNow.AddSeconds(-5);
            await db.FishingAttempts.Where(a => a.Id == attempt.AttemptId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(a => a.StartedUtc, started));
        }
        return attempt;
    }

    private static async Task WithServer(IFishingTreasureRules treasureRules,
        Func<Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>, HttpClient, Task> body)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-fishing-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "fishing.db"),
                "FishingTreasureTestsSecret_2026_LongEnough!",
                builder => builder.ConfigureTestServices(services =>
                    services.AddSingleton(treasureRules)));
            using var client = factory.CreateClient();
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("angler", "angler@example.com", "Password123!", "Password123!"));
            register.EnsureSuccessStatusCode();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            await body(factory, client);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }

    /// <summary>A chest that always (or never) appears with fixed contents.</summary>
    private sealed class FixedTreasureRules(double chance, TreasureLoot[] loot) : IFishingTreasureRules
    {
        public double TreasureChance(TreasureChanceContext context) => chance;
        public IReadOnlyList<TreasureLoot> RollLoot(TreasureLootContext context, IRandomSource random) => loot;
    }
}
