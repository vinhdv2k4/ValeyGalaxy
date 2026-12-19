using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>The shipping bin, its prices, the overnight payment and the shipping collection, as in 1.5.</summary>
[Collection("Database")]
public sealed class ShippingParityTests : IDisposable
{
    /// <summary>
    /// What Utility.getFarmerItemsShippedPercent asks for, from Data/ObjectInformation and
    /// Object.isPotentialBasicShippedCategory.
    /// </summary>
    private static readonly int[] FullShipment =
    [
        16,18,20,22,24,78,88,90,91,92,174,176,180,182,184,186,188,190,192,248,250,252,254,256,257,258,259,260,262,264,266,
        268,270,271,272,274,276,278,280,281,282,283,284,289,296,300,303,304,305,306,307,308,330,334,335,336,337,338,340,342,
        344,346,348,350,376,378,380,382,384,386,388,390,392,393,394,396,397,398,399,400,402,404,406,408,410,412,414,416,417,
        418,420,421,422,424,426,428,430,432,433,436,438,440,442,444,445,446,447,454,459,591,593,595,597,613,614,634,635,636,
        637,638,684,709,724,725,726,766,767,768,769,771,787,807,812,814,815,829,830,832,834,848,851,881,909,910
    ];

    private readonly string directory = Path.Combine(Path.GetTempPath(), "doan-shippingparity-" + Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Program> factory;

    public ShippingParityTests()
    {
        Directory.CreateDirectory(directory);
        factory = DatabaseTestServer.Create(Path.Combine(directory, "shipping.db"), "ShippingParityTestsSecret_2026_LongEnough!");
    }

    public void Dispose()
    {
        factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(directory, true); } catch (IOException) { }
    }

    /// <summary>Object.canBeShipped and Object.countsForShippedCollection.</summary>
    [Fact]
    public void TheCatalogShipsWhatTheOriginalShips()
    {
        var catalog = factory.Services.GetRequiredService<IItemCatalog>();
        bool Ships(string id) => catalog.TryGet(id, out var item) && item.CanShip;
        // Price 0 (Hay, Mixed Seeds), dishes, tackle, artifacts, trash, gems, quality and preserves all ship.
        foreach (string id in new[] { "object_178", "mixed_seeds", "object_194", "object_694", "object_96", "object_168",
                     "object_72", "fish_145", "fish_145@2", "object_348#object_258@2", "wood", "object_286" })
            Assert.True(Ships(id), id);
        // Quest items, the Lucky Purple Shorts, rings, gear, tools and machines do not.
        foreach (string id in new[] { "object_788", "object_460", "object_520", "object_534", "weapon_0", "boot_504", "hat_0",
                     "axe", "big_craftable_12", "furniture_0", "object_434" })
            Assert.False(Ships(id), id);

        Assert.Equal(FullShipment, ShippingRules.FullCollection);
        foreach (string id in new[] { "seeds_parsnip", "object_96", "object_72", "object_194", "object_168", "object_178" })
            Assert.False(ShippingRules.CountsForCollection(id), id);
        // Fish are remembered too, though the collection does not ask for them.
        Assert.True(ShippingRules.CountsForCollection("fish_145"));
        Assert.True(ShippingRules.CountsForCollection("object_433")); // Coffee Bean, a seed that counts
    }

    /// <summary>Object.sellToStorePrice: quality, preserves and their rounding.</summary>
    [Fact]
    public void PricesRoundLikeTheOriginal()
    {
        var catalog = factory.Services.GetRequiredService<IItemCatalog>();
        int Price(string id) => catalog.TryGet(id, out var item) ? item.SellPrice : -1;
        Assert.Equal(new[] { 35, 43, 52, 70 }, new[] { "parsnip", "parsnip@1", "parsnip@2", "parsnip@4" }.Select(Price));
        Assert.Equal(150, Price("object_348#object_258"));      // Blueberry (50) Wine x3
        Assert.Equal(300, Price("object_348#object_258@4"));
        Assert.Equal(78, Price("object_350#parsnip"));          // Juice x2.25 = 78.75
        Assert.Equal(120, Price("object_342#parsnip"));         // Pickles x2 + 50
        Assert.Equal(62, Price("object_812#fish_138"));         // Rainbow Trout (65) Roe: 30 + 32
        Assert.Equal(124, Price("object_447#fish_138"));        // Aged Roe: twice the cut 62
    }

    /// <summary>Farm.lastItemShipped: the last stack comes back once, then nothing until something else ships.</summary>
    [Fact]
    public async Task OnlyTheLastStackComesBackAndOnlyOnce()
    {
        var client = await Farmer();
        await Edit((state, _) => state.InventoryJson = Bag(("wood", 10), ("parsnip", 5)));
        Assert.Equal(new ShippingEntry("wood", 10, 2), (await Ok(Deposit(client, 0, "wood", 10))).LastShipped);
        Assert.Equal(new ShippingEntry("parsnip", 2, 35), (await Ok(Deposit(client, 1, "parsnip", 2))).LastShipped);

        var request = Guid.NewGuid();
        var taken = await Ok(TakeBack(client, request));
        Assert.Null(taken.LastShipped);
        Assert.Equal(5, taken.Inventory.Where(stack => stack.ItemId == "parsnip").Sum(stack => stack.Amount));
        Assert.Equal("wood", Assert.Single(taken.Shipping).ItemId);
        // The same request again changes nothing; a new one is refused: the wood stays in the bin.
        Assert.Equal(5, (await Ok(TakeBack(client, request))).Inventory.Where(stack => stack.ItemId == "parsnip").Sum(stack => stack.Amount));
        await Refused(TakeBack(client));
        // Shipping again offers that stack, and the night clears it.
        Assert.Equal(1, (await Ok(Deposit(client, 1, "parsnip", 1))).LastShipped!.Amount);
        Assert.Null((await Ok(Sleep(client, 2))).LastShipped);
        await Refused(TakeBack(client));
    }

    /// <summary>The bin takes goods only from a farmer beside it.</summary>
    [Fact]
    public async Task TheBinIsUsedFromBesideIt()
    {
        var client = await Farmer();
        await Edit((state, _) => state.InventoryJson = Bag(("wood", 10)));
        await Move(client, 60f, -15.5f);
        await Refused(Deposit(client, 0, "wood", 1));
        await Move(client, 71.5f, -15.5f, "Town");
        await Refused(Deposit(client, 0, "wood", 1));
        await Move(client, 73.5f, -14.5f);
        await Ok(Deposit(client, 0, "wood", 1));
        // More than the stack, another slot's item or an unknown amount are refused.
        await Refused(Deposit(client, 0, "wood", 10));
        await Refused(Deposit(client, 0, "stone", 1));
        await Refused(Deposit(client, 0, "wood", 0));
    }

    /// <summary>Game1._newDayAfterFade: each stack is paid once, however often the night is asked for.</summary>
    [Fact]
    public async Task EveryStackIsPaidExactlyOnce()
    {
        var client = await Farmer();
        await Edit((state, _) => state.InventoryJson = Bag(("parsnip@2", 10), ("wood", 5)));
        var deposit = Guid.NewGuid();
        await Ok(Deposit(client, 0, "parsnip@2", 4, deposit));
        var pending = await Ok(Deposit(client, 0, "parsnip@2", 4, deposit));
        Assert.Equal(4, Assert.Single(pending.Shipping).Amount);
        Assert.Equal(6, pending.Inventory.Single(stack => stack.ItemId == "parsnip@2").Amount);
        pending = await Ok(Deposit(client, 1, "wood", 5));
        long money = pending.Money, total = pending.TotalEarnings;

        // The answer is lost and the client asks again: with the same id, with a new one, and twice at once.
        var night = Guid.NewGuid();
        var settled = await Ok(Sleep(client, 2, night));
        const long paid = 4 * 52 + 5 * 2;
        Assert.Equal(money + paid, settled.Money);
        Assert.Equal(total + paid, settled.TotalEarnings);
        Assert.Empty(settled.Shipping);
        Assert.Equal(settled.Money, (await Ok(Sleep(client, 2, night))).Money);
        await Refused(Sleep(client, 2));
        var next = Guid.NewGuid();
        foreach (var response in await Task.WhenAll(Sleep(client, 3, next), Sleep(client, 3, next))) response.Dispose();

        var saved = await Saved();
        Assert.Equal(money + paid, saved.Money);
        Assert.Equal(3, saved.GameDay);
        // The leaderboard counts the same gold once.
        Assert.Equal(paid, saved.TodayEarnings);
        Assert.Equal("[]", saved.ShippingJson);
    }

    /// <summary>The price is the server's, fixed by the professions the farmer had when the goods went in.</summary>
    [Fact]
    public async Task AProfessionChosenThatNightDoesNotRaiseTheShipment()
    {
        var client = await Farmer();
        await Edit((state, _) =>
        {
            state.SkillsJson = "[2150,0,0,0,0]";
            state.InventoryJson = Bag(("parsnip", 10));
        });
        long money = (await Ok(Deposit(client, 0, "parsnip", 10))).Money;
        await Ok(client.PostAsJsonAsync("/api/game/profession", new ProfessionRequest(Guid.NewGuid(), 0, 5, 1)));
        Assert.Equal(money + 350, (await Ok(Sleep(client, 2))).Money);
    }

    /// <summary>Farmer.shippedBasic: what counts, under the item's own index.</summary>
    [Fact]
    public async Task TheCollectionRemembersTheGoodsThatCount()
    {
        var client = await Farmer();
        await Edit((state, _) => state.InventoryJson = Bag(("object_348#object_258@2", 2), ("object_348", 1), ("fish_145", 1),
            ("seeds_parsnip", 1), ("object_96", 1), ("parsnip@1", 3)));
        string[] bag = ["object_348#object_258@2", "object_348", "fish_145", "seeds_parsnip", "object_96", "parsnip@1"];
        for (int slot = 0; slot < bag.Length; slot++)
            await Ok(Deposit(client, slot, bag[slot], slot == 0 ? 2 : slot == 5 ? 3 : 1));
        var settled = await Ok(Sleep(client, 2));
        Assert.Equal(new[] { new CollectionCount("24", 3), new CollectionCount("348", 3), new CollectionCount("fish_145", 1) },
            settled.ItemsShipped.OrderBy(entry => entry.ItemId, StringComparer.Ordinal));
    }

    /// <summary>ShippingMenu: achievement 34 ("Full Shipment") comes with the last item of the collection.</summary>
    [Fact]
    public async Task ShippingEverythingEarnsFullShipment()
    {
        var client = await Farmer();
        await Edit((state, progress) =>
        {
            foreach (int index in FullShipment.Where(index => index != 388 && index != 24))
                progress.BasicShipped[index.ToString()] = 1;
            progress.BasicShipped["wood"] = 1; // Older saves keep named items by name.
            state.InventoryJson = Bag(("parsnip", 1));
        });
        Assert.DoesNotContain(34, (await Ok(Deposit(client, 0, "parsnip", 1))).Achievements);
        Assert.Contains(34, (await Ok(Sleep(client, 2))).Achievements);
    }

    private async Task<HttpClient> Farmer()
    {
        var client = factory.CreateClient();
        using var register = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(
            "ship" + Guid.NewGuid().ToString("N")[..8], $"s{Guid.NewGuid():N}@example.com", "Password123!", "Password123!"));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
        (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
        await Move(client, 71.5f, -15.5f);
        return client;
    }

    private static async Task Move(HttpClient client, float x, float y, string location = "Farm") =>
        (await client.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(x, y, 0, 1, location))).EnsureSuccessStatusCode();

    private static Task<HttpResponseMessage> Deposit(HttpClient client, int slot, string item, int amount, Guid? id = null) =>
        client.PostAsJsonAsync("/api/game/shipping/deposit", new SellRequest(id ?? Guid.NewGuid(), slot, item, amount));

    private static Task<HttpResponseMessage> TakeBack(HttpClient client, Guid? id = null) =>
        client.PostAsJsonAsync("/api/game/shipping/retrieve", new BackpackRequest(id ?? Guid.NewGuid()));

    private static Task<HttpResponseMessage> Sleep(HttpClient client, int day, Guid? id = null) =>
        client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(id ?? Guid.NewGuid(), day));

    private async Task<PlayerState> Saved()
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<GameDb>().PlayerStates.AsNoTracking().SingleAsync();
    }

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
}
