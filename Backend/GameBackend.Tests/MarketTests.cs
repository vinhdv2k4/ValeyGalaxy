using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

/// <summary>Farm goods' prices by season and supply, and the summary of a finished day's gold.</summary>
[Collection("Database")]
public sealed class MarketTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "doan-market-" + Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Program> factory;

    public MarketTests()
    {
        Directory.CreateDirectory(directory);
        factory = DatabaseTestServer.Create(Path.Combine(directory, "market.db"), "MarketTestsSecret_2026_LongEnoughToSign!!");
    }

    public void Dispose()
    {
        factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(directory, true); } catch (IOException) { }
    }

    // ── The curve alone ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheMoreIsSoldTheLessItBringsDownToABound()
    {
        Assert.Equal(0, Market.Drop(2_000));
        Assert.Equal(10, Market.Drop(12_000));
        Assert.Equal(40, Market.Drop(1_000_000));
        Assert.Equal(60, Market.Percent(100, 99));
        Assert.Equal(125, Market.Percent(400, 0));
    }

    [Fact]
    public void OneBigSaleComesToTheSameAsManySmallOnes()
    {
        foreach (double start in new[] { 0.0, 1_500, 30_000, 80_000 })
        {
            double big = 50_000 * (100 - Market.MeanDrop(start, 50_000)), small = 0;
            for (int i = 0; i < 100; i++) small += 500 * (100 - Market.MeanDrop(start + i * 500, 500));
            Assert.Equal(big, small, 3);
        }
    }

    [Fact]
    public void ThePriceComesBackNightByNight()
    {
        double sold = 500_000, drop = 40;
        for (int night = 0; night < 20; night++)
        {
            sold = Market.AfterNight(sold);
            Assert.True(Market.Drop(sold) <= drop);
            drop = Market.Drop(sold);
        }
        Assert.Equal(0, drop);
        Assert.Equal(0, Market.AfterNight(1));
    }

    // ── Through the server ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task OnlyFarmGoodsFollowTheSeason()
    {
        var client = await Farmer();
        async Task<int[]> Prices(int day)
        {
            await Edit((state, _) =>
            {
                state.GameDay = day;
                state.InventoryJson = Bag(("parsnip", 1), ("object_262", 1), ("object_176", 1), ("wood", 1), ("object_348#object_258", 1));
            });
            return (await State(client)).BagPrices.OrderBy(price => price.Slot).Select(price => price.Price).ToArray();
        }
        // Parsnip 35 (spring), wheat 25 (summer and fall), egg 50, wood 2, wine 150.
        Assert.Equal(new[] { 35, 28, 50, 2, 150 }, await Prices(1));
        Assert.Equal(new[] { 40, 25, 50, 2, 150 }, await Prices(29));
        Assert.Equal(new[] { 40, 25, 50, 2, 150 }, await Prices(57));
        Assert.Equal(new[] { 40, 28, 55, 2, 150 }, await Prices(85));
    }

    [Fact]
    public async Task SellingMuchLowersThePriceAndTheNightsBringItBack()
    {
        var client = await Farmer();
        await Edit((state, _) => state.InventoryJson = Bag(("parsnip", 900), ("parsnip@2", 10), ("green_bean", 10)));
        var before = await State(client);
        var quoted = before.BagPrices.Single(price => price.Slot == 0);
        Assert.Equal(35, quoted.Price);
        Assert.True(quoted.StackPrice < 35);

        // The bin pays what the menu said, for the whole stack.
        var after = await Ok(Deposit(client, 0, "parsnip", 900));
        Assert.Equal(quoted.StackPrice, Assert.Single(after.Shipping).UnitPrice);
        // The starred ones are the same good; the beans are not.
        Assert.True(after.BagPrices.Single(price => price.Slot == 1).Price < 52);
        Assert.True(after.BagPrices.Single(price => price.Slot == 1).SupplyDrop > 25);
        Assert.Equal(40, after.BagPrices.Single(price => price.Slot == 2).Price);

        var morning = await Ok(Sleep(client, 2));
        Assert.Equal(900L * quoted.StackPrice, morning.Money - before.Money);
        double drop = morning.BagPrices.Single(price => price.Slot == 1).SupplyDrop;
        Assert.InRange(drop, 15, 25);
        for (int day = 3; day <= 15; day++) morning = await Ok(Sleep(client, day));
        Assert.Equal(52, morning.BagPrices.Single(price => price.Slot == 1).Price);
    }

    [Fact]
    public async Task TakingTheStackBackUndoesTheSale()
    {
        var client = await Farmer();
        await Edit((state, _) => state.InventoryJson = Bag(("parsnip", 900)));
        int price = (await State(client)).BagPrices.Single().StackPrice;
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(price, Assert.Single((await Ok(Deposit(client, 0, "parsnip", 900))).Shipping).UnitPrice);
            var back = await Ok(client.PostAsJsonAsync("/api/game/shipping/retrieve", new BackpackRequest(Guid.NewGuid())));
            Assert.Equal((35, price), back.BagPrices.Select(bag => (bag.Price, bag.StackPrice)).Single());
        }
    }

    [Fact]
    public async Task TheSameRequestTwiceSellsOnce()
    {
        var client = await Farmer();
        await Edit((state, _) => state.InventoryJson = Bag(("parsnip", 900)));
        var id = Guid.NewGuid();
        await Ok(Deposit(client, 0, "parsnip", 400, id));
        var again = await Ok(Deposit(client, 0, "parsnip", 400, id));
        Assert.Single(again.Shipping);
        Assert.Equal(12.0, again.BagPrices.Single().SupplyDrop); // 400 x 35 = 14,000g sold, the first 2,000g free
    }

    [Fact]
    public async Task ADayIsAddedUpWithItsNight()
    {
        var client = await Farmer();
        await Edit((state, _) =>
        {
            state.Money = 1_000;
            state.GameDay = 7;
            state.ShippingJson = JsonSerializer.Serialize(new[] { new ShippingEntry("parsnip", 10, 35) });
        });
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            var user = (await db.PlayerStates.SingleAsync()).UserId;
            foreach (var (day, reason, amount) in new[]
                     { (6, MoneyReason.Quest, 999L), (7, MoneyReason.ShopPurchase, -80L), (7, MoneyReason.ShopPurchase, -20L) })
                db.MoneyEntries.Add(new MoneyEntry { UserId = user, GameDay = day, Utc = DateTime.UtcNow, Amount = amount, Reason = reason });
            await db.SaveChangesAsync();
        }
        var summary = (await Ok(Sleep(client, 8))).DaySummary!;
        // 350 shipped, 100 spent in shops, 300 of rent.
        Assert.Equal((7, 350L, 400L, 1_050L), (summary.Day, summary.Income, summary.Expense, summary.Money));
        Assert.Equal([new DaySummaryLine(MoneyReason.Shipping, 350), new(MoneyReason.Rent, -300), new(MoneyReason.ShopPurchase, -100)],
            summary.Lines);
        // It is still there after leaving the game, and a day without gold is empty.
        Assert.Equal(7, (await State(client)).DaySummary!.Day);
        Assert.Empty((await Ok(Sleep(client, 9))).DaySummary!.Lines);
    }

    private async Task<HttpClient> Farmer()
    {
        var client = factory.CreateClient();
        using var register = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(
            "market" + Guid.NewGuid().ToString("N")[..8], $"m{Guid.NewGuid():N}@example.com", "Password123!", "Password123!"));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
        (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(71.5f, -15.5f, 0, 1, "Farm"))).EnsureSuccessStatusCode();
        return client;
    }

    private static async Task<GameSnapshot> State(HttpClient client) =>
        (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;

    private static Task<HttpResponseMessage> Deposit(HttpClient client, int slot, string item, int amount, Guid? id = null) =>
        client.PostAsJsonAsync("/api/game/shipping/deposit", new SellRequest(id ?? Guid.NewGuid(), slot, item, amount));

    private static Task<HttpResponseMessage> Sleep(HttpClient client, int day) =>
        client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day));

    private async Task Edit(Action<PlayerState, PlayerProgress> change)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDb>();
        var state = await db.PlayerStates.SingleAsync();
        var progress = PlayerProgress.FromJson(state.ProgressJson);
        change(state, progress);
        state.ProgressJson = JsonSerializer.Serialize(progress);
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
}
