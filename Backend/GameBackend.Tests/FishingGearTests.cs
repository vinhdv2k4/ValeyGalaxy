using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Rods, bait and tackle (FishingRod.attachments, Utility.getFishShopStock) and daily luck.</summary>
[Collection("Database")]
public sealed class FishingGearTests
{
    [Fact]
    public void WillySellsGearByFishingLevel()
    {
        var bamboo = new FishingRodState();
        Assert.DoesNotContain(FishingGear.Bait, FishingGear.ShopStock(bamboo, 1).Keys);
        var level2 = FishingGear.ShopStock(bamboo, 2);
        Assert.Equal(5, level2[FishingGear.Bait]);
        Assert.Equal(1800, level2["rod_fiberglass"]);
        Assert.DoesNotContain("rod_iridium", level2.Keys);
        var level9 = FishingGear.ShopStock(new FishingRodState { UpgradeLevel = FishingGear.Iridium }, 9);
        Assert.Contains(FishingGear.MagnetBait, level9.Keys);
        Assert.DoesNotContain("rod_iridium", level9.Keys); // already owned
    }

    [Fact]
    public void EachHookedFishUsesOneBaitAndWearsTheTackle()
    {
        var rod = new FishingRodState
        {
            UpgradeLevel = FishingGear.Iridium,
            Bait = new StackEntry { ItemId = FishingGear.Bait, Amount = 1 },
            Tackle = new TackleState { ItemId = FishingGear.CorkBobber, Uses = FishingGear.MaxTackleUses - 1 }
        };
        var use = FishingGear.UseForOneFish(rod);
        Assert.Equal((FishingGear.Bait, FishingGear.CorkBobber, true), (use.Bait, use.Tackle, use.TackleBroke));
        Assert.Null(rod.Bait);
        Assert.Null(rod.Tackle);
    }

    [Fact]
    public void DailyLuckIsStablePerDayAndWithinTheOriginalRange()
    {
        var farmer = Guid.NewGuid();
        Assert.Equal(DailyLuck.For(farmer, 7), DailyLuck.For(farmer, 7));
        var rolls = Enumerable.Range(1, 400).Select(day => DailyLuck.For(farmer, day)).ToArray();
        Assert.All(rolls, luck => Assert.InRange(luck, -0.1, 0.1));
        Assert.True(rolls.Distinct().Count() > 50);
    }

    [Fact]
    public void MagnetBaitTreasureHunterAndLuckRaiseTheChestChance()
    {
        var rules = new StardewFishingTreasureRules();
        var none = new HashSet<int>();
        double plain = rules.TreasureChance(new(2, none));
        Assert.Equal(plain + 0.15, rules.TreasureChance(new(2, none, Bait: FishingGear.MagnetBait)), 3);
        Assert.Equal(plain + 0.05, rules.TreasureChance(new(2, none, Tackle: FishingGear.TreasureHunter)), 3);
        Assert.Equal(plain + 0.05, rules.TreasureChance(new(2, none, DailyLuck: 0.1)), 3);
    }

    [Fact]
    public void LostBooksAndArtifactsNeedTheirConditions()
    {
        var rules = new StardewFishingTreasureRules();
        var none = new HashSet<int>();
        bool sawBook = false, sawArtifact = false;
        for (int seed = 0; seed < 4000; seed++)
        {
            var locked = rules.RollLoot(new(3, 5, 1, false, none), new SeededRandomSource(seed));
            Assert.DoesNotContain(locked, loot => loot.Index == 102 || loot.Index is >= 103 and <= 119 or >= 585 and <= 587);
            var open = rules.RollLoot(new(3, 5, 1, false, none, HasFoundArtifacts: true, CanFindLostBook: true),
                new SeededRandomSource(seed));
            sawBook |= open.Any(loot => loot.Index == 102);
            sawArtifact |= open.Any(loot => loot.Index is >= 103 and <= 119);
        }
        Assert.True(sawBook && sawArtifact);
    }

    [Fact]
    public async Task RodsAreBoughtFromWillyAndBaitIsAttachedUsedAndDetached()
    {
        await WithFarmer(async (factory, client) =>
        {
            await SetState(factory, client, fishingXp: 380, money: 10_000,
                new StackEntry { Slot = 0, ItemId = "fishing_rod", Amount = 1 },
                new StackEntry { Slot = 1, ItemId = FishingGear.Bait, Amount = 3 });
            await client.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(5.5f, -5.5f, 0, 1, "FishShop"));

            // The Bamboo Pole holds no bait.
            Assert.Equal(HttpStatusCode.BadRequest, (await Attach(client, 1)).StatusCode);
            var offers = await client.GetFromJsonAsync<ShopOfferList>("/api/game/shop/Willy");
            Assert.Contains(offers!.Offers, offer => offer.ItemId == "rod_fiberglass" && offer.Price == 1800);
            using (var buy = await client.PostAsJsonAsync("/api/game/buy", new BuyRequest(Guid.NewGuid(), "rod_fiberglass", 1, "Willy")))
                Assert.True(buy.IsSuccessStatusCode, await buy.Content.ReadAsStringAsync());

            using var attach = await Attach(client, 1);
            Assert.True(attach.IsSuccessStatusCode, await attach.Content.ReadAsStringAsync());
            var attached = (await attach.Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.Equal((FishingGear.Fiberglass, FishingGear.Bait, 3), (attached.FishingRod.UpgradeLevel, attached.FishingRod.Bait, attached.FishingRod.BaitAmount));
            Assert.Equal(8_200, attached.Money);
            Assert.DoesNotContain(attached.Inventory, stack => stack.ItemId == FishingGear.Bait);

            using var start = await client.PostAsJsonAsync("/api/game/fish/start",
                new StartFishingRequest("FishShop", 5, 7, 1, 600));
            Assert.True(start.IsSuccessStatusCode, await start.Content.ReadAsStringAsync());
            var attempt = (await start.Content.ReadFromJsonAsync<FishingAttemptResponse>())!;
            Assert.Equal(FishingGear.Bait, attempt.Gear!.Bait);
            Assert.Equal(2, attempt.Rod!.BaitAmount);

            using var detach = await client.PostAsJsonAsync("/api/game/fish/detach", new DetachFishingGearRequest(Guid.NewGuid(), "bait"));
            var detached = (await detach.Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.Null(detached.FishingRod.Bait);
            Assert.Equal(2, detached.Inventory.Single(stack => stack.ItemId == FishingGear.Bait).Amount);
        });
    }

    private static Task<HttpResponseMessage> Attach(HttpClient client, int slot) =>
        client.PostAsJsonAsync("/api/game/fish/attach", new AttachFishingGearRequest(Guid.NewGuid(), slot));

    private static async Task SetState(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory,
        HttpClient client, int fishingXp, long money, params StackEntry[] inventory)
    {
        (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDb>();
        string bag = JsonSerializer.Serialize(inventory);
        string skills = JsonSerializer.Serialize(new[] { 0, fishingXp, 0, 0, 0 });
        await db.PlayerStates.ExecuteUpdateAsync(setters => setters.SetProperty(s => s.InventoryJson, bag)
            .SetProperty(s => s.SkillsJson, skills).SetProperty(s => s.Money, money));
    }

    private static async Task WithFarmer(
        Func<Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>, HttpClient, Task> body)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-gear-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "gear.db"),
                "FishingGearTestsSecret_2026_LongEnough!");
            using var client = factory.CreateClient();
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("tackler", "tackler@example.com", "Password123!", "Password123!"));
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
}
