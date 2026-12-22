using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

[Collection("Database")]
public sealed class MachinesATests
{
    private sealed class World : IDisposable
    {
        public required string Directory;
        public required Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Factory;
        public required HttpClient Client;
        public required Guid UserId;

        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
            try { System.IO.Directory.Delete(Directory, true); } catch (IOException) { }
        }

        public async Task Edit(Action<PlayerState, PlayerProgress> change)
        {
            using var scope = Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            var state = await db.PlayerStates.SingleAsync(s => s.UserId == UserId);
            var progress = PlayerProgress.FromJson(state.ProgressJson);
            change(state, progress);
            state.ProgressJson = JsonSerializer.Serialize(progress);
            await db.SaveChangesAsync();
        }

        public async Task Db(Action<GameDb> change)
        {
            using var scope = Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            change(db);
            await db.SaveChangesAsync();
        }

        public async Task StandAt(string location, int x, int y) =>
            (await Client.PostAsJsonAsync("/api/world/presence/sync",
                new { location, x = x + 0.5f, y = 0.5f - y, facingX = 0, facingY = -1 })).EnsureSuccessStatusCode();

        public async Task<HttpResponseMessage> Act(string action, Guid id, string? itemId, int minute) =>
            await Client.PostAsJsonAsync("/api/game/objects/" + action,
                new ObjectActionRequest(Guid.NewGuid(), id.ToString(), itemId, minute));

        public async Task<GameSnapshot> State() => (await Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;

        public async Task Advance(int day) =>
            (await Client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day)))
                .EnsureSuccessStatusCode();

        public IItemCatalog Catalog => Factory.Services.GetRequiredService<IItemCatalog>();
    }

    private static async Task<World> Start(string name, params (string Id, int Amount)[] items)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-machines-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "machines.db"),
            "MachinesATestsSecret_2026_LongEnoughToSign");
        var client = factory.CreateClient();
        using var registration = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(name, name + "@example.com", "Password123!", "Password123!"));
        registration.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            (await registration.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
        (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
        Guid userId;
        using (var scope = factory.Services.CreateScope())
            userId = (await scope.ServiceProvider.GetRequiredService<GameDb>().Users.SingleAsync(u => u.Username == name)).Id;
        var world = new World { Directory = directory, Factory = factory, Client = client, UserId = userId };
        await world.Edit((state, _) =>
        {
            state.BagSize = 36;
            state.InventoryJson = JsonSerializer.Serialize(items.Select((item, slot) =>
                new StackEntry { Slot = slot, ItemId = item.Id, Amount = item.Amount }).ToList());
        });
        return world;
    }

    private static string Obj(int index) => ObjectItemIds.ForIndex(index);

    [Fact]
    public async Task CrystalariumCopiesAGemForeverAndTakesNoPrismaticShard()
    {
        string emerald = Obj(60), quartz = Obj(80), shard = Obj(74);
        using var world = await Start("crystalfarmer", (emerald, 1), (quartz, 2), (shard, 1), ("parsnip", 1));
        var id = Guid.NewGuid();
        await world.Edit((_, progress) => progress.PlacedObjects.Add(new PlacedObject(id, "big_craftable_21", "Farm", 40, 20)));
        await world.StandAt("Farm", 40, 19);
        int day = (await world.State()).GameDay;

        using (var prismatic = await world.Act("load", id, shard, 600)) Assert.False(prismatic.IsSuccessStatusCode);
        using (var crop = await world.Act("load", id, "parsnip", 600)) Assert.False(crop.IsSuccessStatusCode);
        using (var loaded = await world.Act("load", id, emerald, 600))
            Assert.True(loaded.IsSuccessStatusCode, await loaded.Content.ReadAsStringAsync());
        var placed = (await world.State()).PlacedObjects.Single(item => item.Id == id);
        Assert.Equal((emerald, MachineRules.ReadyAt(day, 600, 3000)), (placed.Output, placed.ReadyAt));

        // A different gem replaces the one in progress (the old one is gone); the same gem is refused.
        using (var swapped = await world.Act("load", id, quartz, 610))
            Assert.True(swapped.IsSuccessStatusCode, await swapped.Content.ReadAsStringAsync());
        using (var same = await world.Act("load", id, quartz, 620)) Assert.False(same.IsSuccessStatusCode);
        var state = await world.State();
        placed = state.PlacedObjects.Single(item => item.Id == id);
        Assert.Equal((quartz, (long)day * 1440 + 610 + 420), (placed.Output, placed.ReadyAt));
        Assert.DoesNotContain(state.Inventory, stack => stack.ItemId == emerald);
        Assert.Equal(1, state.Inventory.Single(stack => stack.ItemId == quartz).Amount);

        using (var early = await world.Act("collect", id, null, 1000)) Assert.False(early.IsSuccessStatusCode);
        using (var collected = await world.Act("collect", id, null, 1100))
            Assert.True(collected.IsSuccessStatusCode, await collected.Content.ReadAsStringAsync());
        state = await world.State();
        Assert.Equal(2, state.Inventory.Single(stack => stack.ItemId == quartz).Amount);
        placed = state.PlacedObjects.Single(item => item.Id == id);
        Assert.Equal((quartz, (long)day * 1440 + 1100 + 420), (placed.Output, placed.ReadyAt));

        // Knocked loose, it drops the gem it holds as well.
        using (var picked = await world.Act("pickup", id, null, 1110))
            Assert.True(picked.IsSuccessStatusCode, await picked.Content.ReadAsStringAsync());
        state = await world.State();
        Assert.Equal(3, state.Inventory.Single(stack => stack.ItemId == quartz).Amount);
        Assert.Contains(state.Inventory, stack => stack.ItemId == "big_craftable_21");
        Assert.Empty(state.PlacedObjects);
    }

    [Fact]
    public async Task BeeHouseHoneyTakesTheNearestGrownFlower()
    {
        using var world = await Start("beefarmer");
        var id = Guid.NewGuid();
        await world.Edit((_, progress) =>
            progress.PlacedObjects.Add(new PlacedObject(id, "big_craftable_10", "Farm", 40, 20, "object_340", 0)));
        string tulip = Obj(591), poppy = Obj(376);
        await world.Db(db =>
        {
            // An unripe poppy next door does not count; the grown tulip two tiles away does.
            db.FarmCropStates.Add(new FarmCropState { UserId = world.UserId, TileX = 41, TileY = 19,
                HarvestItemId = poppy, SeedItemId = "x", DaysToGrow = 7, GrowthDays = 3 });
            db.FarmCropStates.Add(new FarmCropState { UserId = world.UserId, TileX = 40, TileY = 21,
                HarvestItemId = tulip, SeedItemId = "x", DaysToGrow = 6, GrowthDays = 6 });
        });
        await world.StandAt("Farm", 40, 19);
        int day = (await world.State()).GameDay;
        using (var collected = await world.Act("collect", id, null, 900))
            Assert.True(collected.IsSuccessStatusCode, await collected.Content.ReadAsStringAsync());
        var state = await world.State();
        string honeyId = Assert.Single(state.Inventory, stack => stack.ItemId.StartsWith("object_340#")).ItemId;
        Assert.True(world.Catalog.TryGet(honeyId, out var honey));
        Assert.True(world.Catalog.TryGet(tulip, out var flower));
        Assert.Equal(100 + flower.SellPrice * 2, honey.SellPrice);
        Assert.Contains("Mật ong", honey.Name);
        // Utility.CalculateMinutesUntilMorning(time, 4): the next batch is ready at dawn four days on.
        var placed = state.PlacedObjects.Single(item => item.Id == id);
        Assert.Equal(("object_340", (long)(day + 4) * 1440 + 360), (placed.Output, placed.ReadyAt));

        // Without a flower within five tiles it is Wild Honey.
        await world.Db(db => db.FarmCropStates.RemoveRange(db.FarmCropStates.Where(c => c.UserId == world.UserId)));
        await world.Edit((_, progress) => progress.PlacedObjects[0] = progress.PlacedObjects[0] with { ReadyAt = 0 });
        using (var wild = await world.Act("collect", id, null, 910))
            Assert.True(wild.IsSuccessStatusCode, await wild.Content.ReadAsStringAsync());
        Assert.Contains((await world.State()).Inventory, stack => stack.ItemId == "object_340");
    }

    [Fact]
    public async Task BeeHouseRestsInWinterAndWormBinMakesBaitDaily()
    {
        using var world = await Start("wormfarmer", ("big_craftable_154", 1));
        await world.StandAt("Farm", 40, 19);
        int day = (await world.State()).GameDay;
        using (var placed = await world.Client.PostAsJsonAsync("/api/game/objects/place",
                   new PlaceObjectRequest(Guid.NewGuid(), "big_craftable_154", "Farm", 40, 20, Minute: 900)))
            Assert.True(placed.IsSuccessStatusCode, await placed.Content.ReadAsStringAsync());
        var bin = (await world.State()).PlacedObjects.Single();
        // Object(685, Game1.random.Next(2, 6)), ready the next morning.
        Assert.Equal(("object_685", (long)(day + 1) * 1440 + 360), (bin.Output, bin.ReadyAt));
        Assert.InRange(bin.OutputCount, 2, 5);

        var bees = Guid.NewGuid();
        await world.Edit((state, progress) =>
        {
            state.GameDay = 84;
            progress.PlacedObjects.Add(new PlacedObject(bees, "big_craftable_10", "Farm", 50, 20, "object_340", 0));
        });
        await world.Advance(85);
        var house = (await world.State()).PlacedObjects.Single(item => item.Id == bees);
        // Winter (days 85-112): nothing in it.
        Assert.Null(house.Output);
        await world.Edit((state, _) => state.GameDay = 112);
        await world.Advance(113);
        house = (await world.State()).PlacedObjects.Single(item => item.Id == bees);
        // Object.DayUpdate on the first spring morning still reads the bedtime clock (midnight when the client sent none):
        // 120 + 400 + 3 x 1600 minutes from 6:00 on.
        Assert.Equal(("object_340", (long)(113 + 3) * 1440 + 360 + 520), (house.Output, house.ReadyAt));
    }

    [Fact]
    public async Task StormChargesLightningRodWithABatteryPack()
    {
        using var world = await Start("rodfarmer");
        var rod = Guid.NewGuid();
        await world.Edit((_, progress) => progress.PlacedObjects.Add(new PlacedObject(rod, "big_craftable_9", "Farm", 40, 20)));
        await world.StandAt("Farm", 40, 19);
        int day = (await world.State()).GameDay;
        // Clear weather: no strikes.
        await world.Edit((_, progress) => progress.WeatherOverrides[day] = DailyEvents.FarmWeather.Clear);
        await world.Advance(++day);
        Assert.Null((await world.State()).PlacedObjects.Single(item => item.Location == "Farm").Output);

        PlacedObject charged = null!;
        for (int tries = 0; tries < 10; tries++)
        {
            await world.Edit((_, progress) => progress.WeatherOverrides[day] = DailyEvents.FarmWeather.Storm);
            await world.Advance(++day);
            charged = (await world.State()).PlacedObjects.Single(item => item.Location == "Farm");
            if (charged.Output != null) break;
        }
        Assert.Equal(("object_787", (long)day * 1440 + 360), (charged.Output, charged.ReadyAt));
        using (var collected = await world.Act("collect", rod, null, 700))
            Assert.True(collected.IsSuccessStatusCode, await collected.Content.ReadAsStringAsync());
        var state = await world.State();
        Assert.Contains(state.Inventory, stack => stack.ItemId == "object_787");
        Assert.Null(state.PlacedObjects.Single(item => item.Location == "Farm").Output);
    }

    [Fact]
    public async Task LightningKillsACropItHits()
    {
        using var world = await Start("stormcrops");
        int day = (await world.State()).GameDay;
        await world.Db(db => db.FarmCropStates.Add(new FarmCropState { UserId = world.UserId, TileX = 60, TileY = 20,
            HarvestItemId = "parsnip", SeedItemId = "parsnip_seeds", DaysToGrow = 40, GrowthDays = 0 }));
        await world.Edit((_, progress) => progress.FarmSoil[60 + 513 * 20] = new FarmSoilTile(60, 20));
        bool dead = false;
        for (int tries = 0; tries < 12 && !dead; tries++)
        {
            await world.Edit((_, progress) => progress.WeatherOverrides[day] = DailyEvents.FarmWeather.Storm);
            await world.Advance(++day);
            using var scope = world.Factory.Services.CreateScope();
            var crop = await scope.ServiceProvider.GetRequiredService<GameDb>().FarmCropStates
                .SingleAsync(c => c.UserId == world.UserId);
            dead = crop.IsDead;
        }
        Assert.True(dead);
    }
}
