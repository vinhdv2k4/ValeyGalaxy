using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>The town's shops follow 1.5: stock by season, year and day, prices, closed days, selling, services.</summary>
[Collection("Database")]
public sealed class TownShopTests
{
    private sealed class Farm : IDisposable
    {
        private readonly string directory = Path.Combine(Path.GetTempPath(), "doan-townshop-" + Guid.NewGuid().ToString("N"));
        public readonly Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Factory;
        public readonly HttpClient Client;

        private Farm()
        {
            Directory.CreateDirectory(directory);
            Factory = DatabaseTestServer.Create(Path.Combine(directory, "shops.db"), "TownShopTestsSecret_2026_LongEnough!");
            Client = Factory.CreateClient();
        }

        public static async Task<Farm> Create()
        {
            var farm = new Farm();
            using var register = await farm.Client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("shopper" + Guid.NewGuid().ToString("N")[..6], $"s{Guid.NewGuid():N}@example.com",
                    "Password123!", "Password123!"));
            farm.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await farm.Client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            return farm;
        }

        public async Task Edit(Action<PlayerState, PlayerProgress> change)
        {
            using var scope = Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            var state = await db.PlayerStates.SingleAsync();
            var progress = PlayerProgress.FromJson(state.ProgressJson);
            change(state, progress);
            state.ProgressJson = JsonSerializer.Serialize(progress);
            await db.SaveChangesAsync();
        }

        public Task Move(string location, float x = 5.5f, float y = -15.5f) =>
            Client.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(x, y, 1, 0, location));

        public async Task<ShopOfferList> Stock(string shop) =>
            (await Client.GetFromJsonAsync<ShopOfferList>("/api/game/shop/" + shop))!;

        public Task<HttpResponseMessage> Buy(string shop, string item, int amount = 1) =>
            Client.PostAsJsonAsync("/api/game/buy", new BuyRequest(Guid.NewGuid(), item, amount, shop));

        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }

    private static int Price(ShopOfferList list, string id) => list.Offers.FirstOrDefault(o => o.ItemId == id)?.Price ?? 0;

    [Fact]
    public async Task PierreStockFollowsSeasonYearAndDay()
    {
        using var farm = await Farm.Create();
        await farm.Move("SeedShop");
        await farm.Edit((state, _) => state.GameDay = 2);
        var spring = await farm.Stock("Pierre");
        Assert.Null(spring.Closed);
        Assert.Equal(20, Price(spring, "seeds_parsnip"));
        Assert.Equal(80, Price(spring, "seeds_cauliflower"));
        Assert.Equal(3400, Price(spring, "cherry_sapling"));
        Assert.Equal(0, Price(spring, "seeds_garlic"));        // year 2 only
        Assert.Equal(0, Price(spring, "basic_fertilizer"));    // from day 15
        Assert.Equal(0, Price(spring, "seeds_melon"));         // summer
        Assert.Equal(1000, Price(spring, "recipe_grass_starter"));

        await farm.Edit((state, _) => state.GameDay = 29);     // summer 1, a Monday
        var summer = await farm.Stock("Pierre");
        Assert.Equal(200, Price(summer, "seeds_sunflower"));
        Assert.Equal(100, Price(summer, "basic_fertilizer"));
        Assert.Equal(0, Price(summer, "seeds_parsnip"));

        await farm.Edit((state, progress) => { state.GameDay = 113; progress.Milestones.Seen.Add("PierreStocklist"); });
        var year2 = await farm.Stock("Pierre");
        Assert.Equal(40, Price(year2, "seeds_garlic"));
        Assert.Equal(150, Price(year2, "object_369"));
        Assert.Equal(120, Price(year2, "seeds_melon"));        // out of season, x1.5 with the stocklist
    }

    [Fact]
    public async Task PierreIsShutOnWednesdaysAndFestivalDays()
    {
        using var farm = await Farm.Create();
        await farm.Move("SeedShop");
        await farm.Edit((state, _) => { state.GameDay = 3; state.Money = 1000; });
        Assert.NotNull((await farm.Stock("Pierre")).Closed);
        Assert.False((await farm.Buy("Pierre", "seeds_parsnip")).IsSuccessStatusCode);

        await farm.Edit((state, _) => state.GameDay = 13);     // Egg Festival
        Assert.NotNull((await farm.Stock("Pierre")).Closed);

        await farm.Edit((state, progress) => { state.GameDay = 3; progress.Milestones.Seen.Add("community_opening"); });
        Assert.Null((await farm.Stock("Pierre")).Closed);
        using var buy = await farm.Buy("Pierre", "seeds_parsnip", 5);
        Assert.True(buy.IsSuccessStatusCode, await buy.Content.ReadAsStringAsync());
        Assert.Equal(900, (await buy.Content.ReadFromJsonAsync<GameSnapshot>())!.Money);
    }

    [Fact]
    public async Task JojaChargesMoreThanPierreAndLessForMembers()
    {
        using var farm = await Farm.Create();
        await farm.Move("JojaMart");
        await farm.Edit((state, _) => state.GameDay = 2);
        var joja = await farm.Stock("JojaMart");
        Assert.Equal(25, Price(joja, "seeds_parsnip"));
        Assert.Equal(75, Price(joja, "object_167"));
        Assert.Equal(0, Price(joja, "seeds_rice"));
        await farm.Edit((_, progress) => progress.Milestones.Seen.Add("JojaMember"));
        Assert.Equal(20, Price(await farm.Stock("JojaMart"), "seeds_parsnip"));
    }

    [Fact]
    public async Task GusSellsDrinksAndTeachesEachRecipeOnce()
    {
        using var farm = await Farm.Create();
        await farm.Move("Saloon");
        await farm.Edit((state, _) => { state.GameDay = 2; state.Money = 1000; });
        var saloon = await farm.Stock("Gus");
        Assert.Equal(400, Price(saloon, "object_346"));
        Assert.Equal(300, Price(saloon, "coffee"));
        Assert.Equal(50, Price(saloon, "recipe_object_210"));
        Assert.DoesNotContain(saloon.Offers, o => o.ItemId == "recipe_object_223"); // Cookies need Evelyn's event
        using var buy = await farm.Buy("Gus", "recipe_object_210");
        Assert.True(buy.IsSuccessStatusCode, await buy.Content.ReadAsStringAsync());
        Assert.Equal(950, (await buy.Content.ReadFromJsonAsync<GameSnapshot>())!.Money);
        Assert.DoesNotContain((await farm.Stock("Gus")).Offers, o => o.ItemId == "recipe_object_210");
        Assert.False((await farm.Buy("Gus", "recipe_object_210")).IsSuccessStatusCode);
    }

    [Fact]
    public async Task ShopsBuyOnlyTheirCategoriesAndPierreResellsNextDay()
    {
        using var farm = await Farm.Create();
        await farm.Edit((state, _) =>
        {
            state.GameDay = 2;
            state.InventoryJson = JsonSerializer.Serialize(new[] { new StackEntry { Slot = 0, ItemId = "parsnip", Amount = 3 } });
        });
        await farm.Move("Blacksmith");
        Assert.Empty((await farm.Stock("Clint")).Buys!);
        Assert.False((await farm.Client.PostAsJsonAsync("/api/game/sell",
            new SellRequest(Guid.NewGuid(), 0, "parsnip", 1, "Clint"))).IsSuccessStatusCode);

        await farm.Move("SeedShop");
        Assert.Contains((await farm.Stock("Pierre")).Buys!, sale => sale.ItemId == "parsnip" && sale.Price == 35);
        using var sell = await farm.Client.PostAsJsonAsync("/api/game/sell", new SellRequest(Guid.NewGuid(), 0, "parsnip", 2, "Pierre"));
        Assert.True(sell.IsSuccessStatusCode, await sell.Content.ReadAsStringAsync());
        Assert.DoesNotContain((await farm.Stock("Pierre")).Offers, o => o.Shelf);
        // ShopLocation.DayUpdate puts it on the shelf next morning (the nightly sales are random).
        await farm.Edit((_, progress) =>
        {
            var waiting = Assert.Single(progress.ShopShelf!);
            Assert.Equal(("parsnip", 2, false), (waiting.ItemId, waiting.Amount, waiting.OnShelf));
            waiting.OnShelf = true;
        });
        var shelf = (await farm.Stock("Pierre")).Offers.Single(o => o.Shelf);
        Assert.Equal("parsnip", shelf.ItemId);
        Assert.Equal(35, shelf.Price);

        // Buying one's own sale back undoes it for the leaderboard: selling and rebuying the same
        // parsnips day after day must not pile up earnings.
        long earnedBefore = 0, todayBefore = 0;
        await farm.Edit((state, _) => (earnedBefore, todayBefore) = (state.TotalEarnings, state.TodayEarnings));
        Assert.Equal(70, earnedBefore);
        Assert.Equal(70, todayBefore);
        using var buyBack = await farm.Client.PostAsJsonAsync("/api/game/buy",
            new BuyRequest(Guid.NewGuid(), "parsnip", 2, "Pierre", FromShelf: true));
        Assert.True(buyBack.IsSuccessStatusCode, await buyBack.Content.ReadAsStringAsync());
        long earnedAfter = -1, todayAfter = -1;
        await farm.Edit((state, _) => (earnedAfter, todayAfter) = (state.TotalEarnings, state.TodayEarnings));
        Assert.Equal(0, earnedAfter);
        Assert.Equal(0, todayAfter); // today's leaderboard score loses the sale too
    }

    [Fact]
    public async Task SpecialShopsKeepTheirDaysAndConditions()
    {
        using var farm = await Farm.Create();
        // Travelling cart: Fridays and Sundays only.
        await farm.Move("Forest");
        await farm.Edit((state, _) => state.GameDay = 4);
        Assert.NotNull((await farm.Stock("Traveler")).Closed);
        await farm.Edit((state, _) => state.GameDay = 5);
        var cart = await farm.Stock("Traveler");
        Assert.Null(cart.Closed);
        Assert.True(cart.Offers.Length >= 10);
        Assert.Equal(cart.Offers.Select(o => o.ItemId), (await farm.Stock("Traveler")).Offers.Select(o => o.ItemId));

        // Hat Mouse: only after an achievement.
        Assert.NotNull((await farm.Stock("HatMouse")).Closed);
        await farm.Edit((_, progress) => progress.Achievements.Add(0));
        Assert.Contains((await farm.Stock("HatMouse")).Offers, o => o.ItemId == "hat_18" && o.Price == 1000);

        // Ice cream: summer only, 250g.
        await farm.Move("Town");
        Assert.NotNull((await farm.Stock("IceCream")).Closed);
        await farm.Edit((state, _) => state.GameDay = 30);
        Assert.Equal(250, Price(await farm.Stock("IceCream"), "object_233"));

        // Desert trader: barter for items.
        await farm.Move("Desert");
        var trade = (await farm.Stock("DesertTrader")).Offers.Single(o => o.ItemId == "object_275");
        Assert.Equal(("object_749", 5), (trade.TradeItem!, trade.TradeAmount));
        Assert.False((await farm.Buy("DesertTrader", "object_275")).IsSuccessStatusCode);
        await farm.Edit((state, _) =>
            state.InventoryJson = JsonSerializer.Serialize(new[] { new StackEntry { Slot = 0, ItemId = "object_749", Amount = 5 } }));
        using var barter = await farm.Buy("DesertTrader", "object_275");
        Assert.True(barter.IsSuccessStatusCode, await barter.Content.ReadAsStringAsync());
        var bag = (await barter.Content.ReadFromJsonAsync<GameSnapshot>())!.Inventory;
        Assert.DoesNotContain(bag, s => s.ItemId == "object_749");
        Assert.Contains(bag, s => s.ItemId == "object_275");

        // Harvey's clinic.
        await farm.Move("Hospital");
        Assert.Equal(1000, Price(await farm.Stock("Harvey"), "object_349"));
        // The dwarf trades only once the farmer understands Dwarvish.
        await farm.Move("Mine");
        Assert.NotNull((await farm.Stock("Dwarf")).Closed);
    }

    [Fact]
    public async Task WillySellsTheTrainingRodToBeginners()
    {
        using var farm = await Farm.Create();
        await farm.Move("FishShop");
        await farm.Edit((state, _) => { state.GameDay = 2; state.Money = 1000; });
        var offer = (await farm.Stock("Willy")).Offers.Single(o => o.ItemId == "rod_training");
        Assert.Equal(25, offer.Price);
        Assert.True((await farm.Buy("Willy", "rod_training")).IsSuccessStatusCode);
        Assert.DoesNotContain((await farm.Stock("Willy")).Offers, o => o.ItemId == "rod_training");
    }

    [Fact]
    public async Task KrobusLimitsHisDailyStock()
    {
        using var farm = await Farm.Create();
        await farm.Move("Sewer");
        await farm.Edit((state, progress) => { state.GameDay = 2; state.Money = 5000; progress.Milestones.Seen.Add("rustyKey"); });
        var offer = (await farm.Stock("Krobus")).Offers.Single(o => o.ItemId == "object_769");
        Assert.Equal((100, 10), (offer.Price, offer.Stock));
        Assert.True((await farm.Buy("Krobus", "object_769", 10)).IsSuccessStatusCode);
        Assert.False((await farm.Buy("Krobus", "object_769")).IsSuccessStatusCode);
        Assert.DoesNotContain((await farm.Stock("Krobus")).Offers, o => o.ItemId == "object_769");
    }

    [Fact]
    public async Task MarlonSellsBackOneLostItemByMailTheNextDay()
    {
        using var farm = await Farm.Create();
        await farm.Move("AdventureGuild", 5.5f, -12.5f);
        await farm.Edit((state, progress) =>
        {
            state.GameDay = 3; state.Money = 1000;
            progress.ItemsLostLastDeath = [new StackEntry { ItemId = "parsnip", Amount = 5 }, new StackEntry { ItemId = "object_80", Amount = 2 },
                new StackEntry { ItemId = "parsnip", Amount = 3 }];
        });
        var stock = await farm.Stock("MarlonRecovery");
        // Farmer.itemsLostLastDeath keeps each lost stack apart.
        Assert.Equal(new[] { 5, 3 }, stock.Offers.Where(o => o.ItemId == "parsnip").Select(o => o.Stock).ToArray());
        var parsnip = stock.Offers.First(o => o.ItemId == "parsnip");
        // Utility.getSellToStorePriceOfItem counts the stack: the price brings all five back in one click.
        Assert.Equal((175, 5), (parsnip.Price, parsnip.Stock));
        Assert.True((await farm.Buy("MarlonRecovery", "parsnip")).IsSuccessStatusCode);
        // Buying one lost item gives up the rest.
        Assert.Empty((await farm.Stock("MarlonRecovery")).Offers);
        var mail = () => farm.Client.PostAsJsonAsync("/api/game/marlon/recovered-mail", new BackpackRequest(Guid.NewGuid()));
        Assert.False((await mail()).IsSuccessStatusCode);
        await farm.Edit((state, _) => state.GameDay = 4);
        Assert.True((await mail()).IsSuccessStatusCode);
        using var snapshot = JsonDocument.Parse(await farm.Client.GetStringAsync("/api/game/state"));
        Assert.Contains(snapshot.RootElement.GetProperty("inventory").EnumerateArray(),
            stack => stack.GetProperty("itemId").GetString() == "parsnip" && stack.GetProperty("amount").GetInt32() == 5);
        Assert.Equal(1000 - 5 * 35, snapshot.RootElement.GetProperty("money").GetInt64());
    }
}
