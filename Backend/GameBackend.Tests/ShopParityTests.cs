using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>ShopMenu, the guild's stock and Gil, the buy-back list and the shared daily stock, as in 1.5.</summary>
[Collection("Database")]
public sealed class ShopParityTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "doan-shopparity-" + Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Program> factory;

    public ShopParityTests()
    {
        Directory.CreateDirectory(directory);
        factory = DatabaseTestServer.Create(Path.Combine(directory, "shops.db"), "ShopParityTestsSecret_2026_LongEnough!");
    }

    public void Dispose()
    {
        factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(directory, true); } catch (IOException) { }
    }

    /// <summary>Utility.getFishShopStock: the order of Willy's rows at fishing level 10.</summary>
    [Fact]
    public void WillyListsHisGoodsInTheOriginalOrder() =>
        Assert.Equal(
            ["object_219", "object_685", "object_686", "object_694", "object_692", "object_693", "object_695",
                "object_691", "object_687", "object_703", "fishing_rod", "rod_training", "rod_fiberglass", "rod_iridium"],
            FishingGear.ShopStock(new FishingRodState(), 10).Keys);

    private async Task<HttpClient> Farmer(string location, float x = 1f, float y = 1f)
    {
        var client = factory.CreateClient();
        using var register = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(
            "shop" + Guid.NewGuid().ToString("N")[..8], $"s{Guid.NewGuid():N}@example.com", "Password123!", "Password123!"));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
        (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
        await Move(client, location, x, y);
        return client;
    }

    private static async Task Move(HttpClient client, string location, float x = 1f, float y = 1f) =>
        (await client.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(x, y, 0, 1, location))).EnsureSuccessStatusCode();

    /// <summary>Changes every saved farm (the tests that use it have one).</summary>
    private async Task Edit(Action<PlayerState, PlayerProgress> change)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDb>();
        foreach (var state in await db.PlayerStates.ToListAsync())
        {
            var progress = PlayerProgress.FromJson(state.ProgressJson);
            change(state, progress);
            state.ProgressJson = JsonSerializer.Serialize(progress);
        }
        await db.SaveChangesAsync();
    }

    private static string Bag(params (string Id, int Amount)[] stacks) => JsonSerializer.Serialize(
        stacks.Select((stack, slot) => new StackEntry { Slot = slot, ItemId = stack.Id, Amount = stack.Amount }));

    private static async Task<ShopOfferList> Stock(HttpClient client, string shop, string? visit = null) =>
        (await client.GetFromJsonAsync<ShopOfferList>($"/api/game/shop/{shop}" + (visit == null ? "" : "?visit=" + visit)))!;

    private static Task<HttpResponseMessage> Buy(HttpClient client, string shop, string item, int amount = 1,
        string? visit = null, bool back = false) => client.PostAsJsonAsync("/api/game/buy",
        new BuyRequest(Guid.NewGuid(), item, amount, shop, Visit: visit, BuyBack: back));

    private static Task<HttpResponseMessage> Sell(HttpClient client, string shop, int slot, string item, int amount,
        string? visit = null, bool single = false) => client.PostAsJsonAsync("/api/game/sell",
        new SellRequest(Guid.NewGuid(), slot, item, amount, shop, visit, single));

    private static async Task<GameSnapshot> Ok(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
    }

    private static async Task Refused(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        Assert.False(response.IsSuccessStatusCode);
    }

    [Fact]
    public async Task EveryFarmerFindsTheSameStockOnTheSameDay()
    {
        var first = await Farmer("Forest");
        var second = await Farmer("Forest");
        var seenRobin = new HashSet<string>();
        // Sunday, Friday, then each other weekday.
        foreach (int day in new[] { 7, 5, 8, 9, 10, 11, 13 + 7, 6, 4 })
        {
            await Edit((state, progress) => { state.GameDay = day; progress.Milestones.Seen.Add("rustyKey"); });
            foreach (string shop in new[] { "Robin", "Sandy", "Krobus", "Traveler", "Gus" })
            {
                var mine = (await Stock(first, shop)).Offers;
                Assert.Equal(mine, (await Stock(second, shop)).Offers);
                if (shop == "Robin") seenRobin.Add(string.Join(',', mine.Select(offer => offer.ItemId)));
            }
        }
        Assert.Equal(9, seenRobin.Count); // and it changes with the day
    }

    [Fact]
    public async Task RobinsListKeepsItsOrderAndTheDeluxeBedNeedsTheSecondUpgrade()
    {
        var client = await Farmer("ScienceHouse", 8.5f, -19.5f);
        await Edit((state, _) => state.GameDay = 1);
        var robin = (await Stock(client, "Robin")).Offers.Select(offer => offer.ItemId).ToArray();
        Assert.Equal(["wood", "stone", "furniture_1614", "furniture_1616", "furniture_0", "furniture_192", "furniture_704",
            "furniture_1120", "furniture_1216", "furniture_1391"], robin.Take(10));
        Assert.True(Array.IndexOf(robin, "furniture_1402") < Array.IndexOf(robin, "big_craftable_208"));
        Assert.DoesNotContain("furniture_2076", robin);
        Assert.DoesNotContain("big_craftable_211", robin); // winter, or from year 2
    }

    [Fact]
    public async Task MarlonPaysHalfTheRingsPriceAndEveryWeaponItsLevel()
    {
        var client = await Farmer("AdventureGuild", 5.5f, -12.5f);
        await Edit((state, _) =>
        {
            state.GameDay = 2;
            state.InventoryJson = Bag(("object_529", 1), ("weapon_13", 1), ("weapon_4", 1), ("weapon_2", 1), ("weapon_32", 1), ("boot_504", 1));
        });
        var buys = (await Stock(client, "Marlon")).Buys!.ToDictionary(sale => sale.ItemId, sale => sale.Price);
        Assert.Equal(100, buys["object_529"]);  // Ring.salePrice 200 / 2
        Assert.Equal(300, buys["weapon_13"]);   // MeleeWeapon.getItemLevel 6
        Assert.Equal(650, buys["weapon_4"]);    // level 13
        Assert.Equal(450, buys["weapon_2"]);    // the Dark Sword's own +20
        Assert.False(buys.ContainsKey("weapon_32")); // a slingshot is a tool
    }

    [Fact]
    public async Task GilRewardsEachGoalOnceAndMarlonSellsItAfterwards()
    {
        var client = await Farmer("AdventureGuild", 5.5f, -12.5f);
        Task<HttpResponseMessage> Gil() => client.PostAsJsonAsync("/api/game/guild/gil", new BackpackRequest(Guid.NewGuid()));
        await Edit((state, progress) =>
        {
            state.GameDay = 2;
            state.InventoryJson = Bag();
            progress.MonstersKilled["Skeleton"] = 30;
            progress.MonstersKilled["Skeleton Mage"] = 19;
            progress.MonstersKilled["Bug"] = 125;
        });
        await Refused(Gil()); // too far from his chair
        await Move(client, "AdventureGuild", 11.5f, -12.5f);
        var first = await Ok(Gil());
        Assert.Contains(first.Inventory, stack => stack.ItemId == "weapon_13");
        Assert.DoesNotContain(first.Inventory, stack => stack.ItemId == "hat_8"); // 49 of 50
        await Refused(Gil());
        await Edit((_, progress) => progress.MonstersKilled["Skeleton"]++);
        Assert.Contains((await Ok(Gil())).Inventory, stack => stack.ItemId == "hat_8");

        await Move(client, "AdventureGuild", 5.5f, -12.5f);
        var offers = (await Stock(client, "Marlon")).Offers;
        Assert.Equal(10000, offers.Single(offer => offer.ItemId == "weapon_13").Price);
        Assert.Equal(20000, offers.Single(offer => offer.ItemId == "hat_8").Price);
        Assert.DoesNotContain(offers, offer => offer.ItemId is "object_520" or "weapon_4");
        await Edit((_, progress) => progress.Milestones.Seen.Add("galaxySword"));
        var ids = (await Stock(client, "Marlon")).Offers.Select(offer => offer.ItemId).ToArray();
        int sword = Array.IndexOf(ids, "weapon_4");
        Assert.Equal(["weapon_4", "weapon_23", "weapon_29", "boot_504"], ids.Skip(sword).Take(4));
    }

    [Fact]
    public async Task ASaleCanBeUndoneUntilTheMenuCloses()
    {
        var client = await Farmer("SeedShop");
        await Edit((state, _) => { state.GameDay = 2; state.Money = 0; state.InventoryJson = Bag(("parsnip", 10), ("seeds_cranberry", 1)); });
        Assert.Equal(350, (await Ok(Sell(client, "Pierre", 0, "parsnip", 10, "a"))).Money);
        Assert.DoesNotContain((await Stock(client, "Pierre")).Offers, offer => offer.BuyBack);
        var back = Assert.Single((await Stock(client, "Pierre", "a")).Offers, offer => offer.BuyBack);
        Assert.Equal(("parsnip", 35, 10), (back.ItemId, back.Price, back.Stock));

        await Refused(Buy(client, "Pierre", "parsnip", 11, "a", true));
        var undone = await Ok(Buy(client, "Pierre", "parsnip", 4, "a", true));
        Assert.Equal(350 - 4 * 35, undone.Money);
        await Edit((state, progress) =>
        {
            Assert.Equal(210, state.TotalEarnings);
            Assert.Equal(6, Assert.Single(progress.ShopShelf!).Amount); // tomorrow's shelf loses them too
        });
        // The menu was closed and opened again: a new list.
        await Refused(Buy(client, "Pierre", "parsnip", 1, "b", true));
        // Cranberry Seeds sell at half their price (Object.sellToStorePrice, 493).
        Assert.Equal(60, (await Stock(client, "Pierre")).Buys!.Single(sale => sale.ItemId == "seeds_cranberry").Price);
    }

    [Fact]
    public async Task OneAtATimeSalesRarelyReachTheShelf()
    {
        var client = await Farmer("SeedShop");
        await Edit((state, _) => { state.GameDay = 2; state.Money = 0; state.InventoryJson = Bag(("parsnip", 40)); });
        // Each sale in a menu of its own: 4% each, so 40 of them never all land on the shelf.
        for (int i = 0; i < 40; i++) await Ok(Sell(client, "Pierre", 0, "parsnip", 1, "v" + i, single: true));
        await Edit((state, progress) =>
        {
            Assert.Equal(1400, state.Money);
            Assert.True((progress.ShopShelf?.Sum(item => item.Amount) ?? 0) < 20);
        });
    }

    [Fact]
    public async Task TheShelfSellsAtTodaysPriceAndAFullOneTakesNoMore()
    {
        var client = await Farmer("SeedShop");
        await Edit((state, progress) =>
        {
            state.GameDay = 2;
            progress.Professions.Add(1); // Tiller: 10% more for crops
            progress.ShopShelf = [new ShopShelfItem { Shop = "Pierre", ItemId = "parsnip", Amount = 3, Price = 35, SoldDay = 1, OnShelf = true }];
        });
        Assert.Equal(38, (await Stock(client, "Pierre")).Offers.Single(offer => offer.Shelf).Price);

        await Edit((_, progress) =>
        {
            progress.ShopShelf = Enumerable.Range(0, 11).Select(i => new ShopShelfItem
                { Shop = "Pierre", ItemId = "object_" + (194 + i), Amount = 900, SoldDay = 1, OnShelf = true }).ToList();
            progress.ShopShelf.Add(new ShopShelfItem { Shop = "Pierre", ItemId = "object_194", Amount = 5, SoldDay = 2 });
        });
        (await client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), 3))).EnsureSuccessStatusCode();
        await Edit((_, progress) => Assert.Equal(5, Assert.Single(progress.ShopShelf!, item => !item.OnShelf).Amount));
    }

    [Fact]
    public async Task KrobusStardropIsEatenWhenBought()
    {
        var client = await Farmer("Sewer");
        await Edit((state, progress) =>
        {
            state.GameDay = 2; state.Money = 20000;
            state.InventoryJson = Bag();
            progress.Milestones.Seen.Add("rustyKey");
        });
        var bought = await Ok(Buy(client, "Krobus", "object_434"));
        Assert.Equal((0L, 1), (bought.Money, bought.StardropsEaten));
        Assert.DoesNotContain(bought.Inventory, stack => stack.ItemId == "object_434");
        Assert.DoesNotContain((await Stock(client, "Krobus")).Offers, offer => offer.ItemId == "object_434");
    }

    [Fact]
    public async Task TheBackpackWaitsForPierreToOpen()
    {
        var client = await Farmer("SeedShop");
        await Edit((state, _) => { state.GameDay = 3; state.Money = 2000; });
        Task<HttpResponseMessage> Backpack() => client.PostAsJsonAsync("/api/game/backpack", new BackpackRequest(Guid.NewGuid()));
        await Refused(Backpack());
        await Edit((state, _) => state.GameDay = 4);
        Assert.Equal(0, (await Ok(Backpack())).Money);
    }
}
