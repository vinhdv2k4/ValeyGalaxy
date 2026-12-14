using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

[Collection("Database")]
public sealed class HouseCellarTests
{
    private const string Cask = "big_craftable_163";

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

        public async Task StandAt(string location, int x, int y) =>
            (await Client.PostAsJsonAsync("/api/world/presence/sync",
                new { location, x = x + 0.5f, y = 0.5f - y, facingX = 0, facingY = -1 })).EnsureSuccessStatusCode();

        public async Task<HttpResponseMessage> Act(string action, Guid id, string? itemId) =>
            await Client.PostAsJsonAsync("/api/game/objects/" + action,
                new ObjectActionRequest(Guid.NewGuid(), id.ToString(), itemId, 600));

        public async Task<HttpResponseMessage> OrderUpgrade()
        {
            await StandAt("ScienceHouse", 8, 19);
            return await Client.PostAsJsonAsync("/api/game/robin/upgrade-house", new BackpackRequest(Guid.NewGuid()));
        }

        public async Task<GameSnapshot> State() => (await Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;

        public async Task NextDay()
        {
            int day = (await State()).GameDay + 1;
            using var response = await Client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day));
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }
    }

    private static async Task<World> Start(string name, long money, params (string Id, int Amount)[] items)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-house-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "house.db"),
            "HouseCellarTestsSecret_2026_LongEnoughToSign");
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
            state.Money = money;
            state.BagSize = 36;
            state.InventoryJson = JsonSerializer.Serialize(items.Select((item, slot) =>
                new StackEntry { Slot = slot, ItemId = item.Id, Amount = item.Amount }).ToList());
        });
        return world;
    }

    [Fact]
    public async Task RobinUpgradesTheHouseThreeTimesAndMovesItsContents()
    {
        using var world = await Start("houseowner", 200_000, ("wood", 450), ("object_709", 150));
        var keg = Guid.NewGuid();
        var chest = Guid.NewGuid();
        await world.Edit((state, progress) =>
        {
            progress.PlacedObjects.Add(new PlacedObject(keg, "big_craftable_12", "FarmHouse", 5, 6));
            state.ChestsJson = JsonSerializer.Serialize(new List<ChestEntry>
                { new() { Id = chest, Name = "Rương", Location = "FarmHouse", TileX = 4, TileY = 7 } });
        });

        // GameLocation.houseUpgradeAccept, level 0: 10,000g and 450 wood, ready in 3 days.
        using (var first = await world.OrderUpgrade()) Assert.True(first.IsSuccessStatusCode, await first.Content.ReadAsStringAsync());
        var state = await world.State();
        Assert.Equal(190_000, state.Money);
        Assert.Equal(0, state.HouseLevel);
        Assert.Equal(state.GameDay + 3, state.HouseUpgradeDay);
        Assert.DoesNotContain(state.Inventory, stack => stack.ItemId == "wood");
        // One upgrade at a time.
        using (var again = await world.OrderUpgrade()) Assert.False(again.IsSuccessStatusCode);
        for (int i = 0; i < 3; i++) await world.NextDay();
        state = await world.State();
        Assert.Equal(1, state.HouseLevel);
        // moveObjectsForHouseUpgrade(1): shiftObjects(6, 0).
        Assert.Equal((11, 6), state.PlacedObjects.Where(o => o.Id == keg).Select(o => (o.X, o.Y)).Single());
        Assert.Equal((10, 7), state.Chests.Where(c => c.Id == chest).Select(c => (c.TileX, c.TileY)).Single());

        // Level 1: 50,000g and 150 hardwood.
        using (var second = await world.OrderUpgrade()) Assert.True(second.IsSuccessStatusCode, await second.Content.ReadAsStringAsync());
        state = await world.State();
        Assert.True(state.Money <= 140_000);
        Assert.Equal(1, state.HouseLevel);
        Assert.DoesNotContain(state.Inventory, stack => stack.ItemId == "object_709");
        for (int i = 0; i < 3; i++) await world.NextDay();
        state = await world.State();
        Assert.Equal(2, state.HouseLevel);
        // moveObjectsForHouseUpgrade(2): (3, 9) on the 1.5 map, (18, 19) on this FarmHouse2 map.
        Assert.Equal((29, 25), state.PlacedObjects.Where(o => o.Id == keg).Select(o => (o.X, o.Y)).Single());
        Assert.Equal((28, 26), state.Chests.Where(c => c.Id == chest).Select(c => (c.TileX, c.TileY)).Single());
        Assert.DoesNotContain(state.PlacedObjects, o => o.Location == "Cellar");

        // Level 2: 100,000g, no material; the cellar opens with its 33 casks and the Cask recipe.
        long before = state.Money;
        using (var third = await world.OrderUpgrade()) Assert.True(third.IsSuccessStatusCode, await third.Content.ReadAsStringAsync());
        Assert.Equal(before - 100_000, (await world.State()).Money);
        for (int i = 0; i < 3; i++) await world.NextDay();
        state = await world.State();
        Assert.Equal(3, state.HouseLevel);
        Assert.Equal((29, 25), state.PlacedObjects.Where(o => o.Id == keg).Select(o => (o.X, o.Y)).Single());
        var casks = state.PlacedObjects.Where(o => o.Location == "Cellar").ToList();
        Assert.Equal(33, casks.Count);
        Assert.All(casks, cask => Assert.Equal(Cask, cask.ItemId));
        Assert.Contains(casks, cask => cask.X == 6 && cask.Y == 8);
        Assert.Contains(casks, cask => cask.X == 16 && cask.Y == 12);
        Assert.Contains("Cask", state.LearnedShopRecipes);
        using (var fourth = await world.OrderUpgrade()) Assert.False(fourth.IsSuccessStatusCode);
    }

    [Fact]
    public async Task AnOldSaveWithTheFirstUpgradeIsLevelOneAndPaysForTheSecond()
    {
        using var world = await Start("oldsave", 49_999, ("object_709", 150));
        await world.Edit((state, progress) =>
        {
            state.GameDay = 10;
            progress.HouseUpgradeDay = 4;
        });
        var state = await world.State();
        Assert.Equal(1, state.HouseLevel);
        using (var poor = await world.OrderUpgrade()) Assert.False(poor.IsSuccessStatusCode);
        await world.Edit((s, _) => s.Money = 50_000);
        using (var order = await world.OrderUpgrade()) Assert.True(order.IsSuccessStatusCode, await order.Content.ReadAsStringAsync());
        state = await world.State();
        Assert.Equal(0, state.Money);
        Assert.Equal(1, state.HouseLevel);
        Assert.Equal(13, state.HouseUpgradeDay);
    }

    [Fact]
    public async Task CasksAgeOnlyInTheCellarAndCanBeEmptiedEarly()
    {
        using var world = await Start("cellarmaster", 0, ("object_424", 2), ("parsnip", 1), ("object_348#object_398", 1));
        var cask = Guid.NewGuid();
        var wineCask = Guid.NewGuid();
        var farmCask = Guid.NewGuid();
        await world.Edit((_, progress) =>
        {
            progress.HouseLevelBase = 2;
            progress.HouseUpgradeDay = 1;
            progress.PlacedObjects.Add(new PlacedObject(cask, Cask, "Cellar", 6, 8));
            progress.PlacedObjects.Add(new PlacedObject(wineCask, Cask, "Cellar", 7, 8));
            progress.PlacedObjects.Add(new PlacedObject(farmCask, Cask, "Farm", 40, 20));
        });

        // Cask.IsValidCaskLocation.
        await world.StandAt("Farm", 40, 20);
        using (var outside = await world.Act("cask-fill", farmCask, "object_424")) Assert.False(outside.IsSuccessStatusCode);
        await world.StandAt("Cellar", 6, 8);
        using (var crop = await world.Act("cask-fill", cask, "parsnip")) Assert.False(crop.IsSuccessStatusCode);
        using (var cheese = await world.Act("cask-fill", cask, "object_424"))
            Assert.True(cheese.IsSuccessStatusCode, await cheese.Content.ReadAsStringAsync());
        using (var full = await world.Act("cask-fill", cask, "object_424")) Assert.False(full.IsSuccessStatusCode);
        using (var wine = await world.Act("cask-fill", wineCask, "object_348#object_398"))
            Assert.True(wine.IsSuccessStatusCode, await wine.Content.ReadAsStringAsync());
        var state = await world.State();
        Assert.Equal(1, state.Inventory.Single(stack => stack.ItemId == "object_424").Amount);
        // Not ready before iridium: the plain collect waits.
        using (var notReady = await world.Act("collect", cask, null)) Assert.False(notReady.IsSuccessStatusCode);

        // Cheese ages 4 days a day from 56: silver at 42 (4th morning), gold at 28 (7th), iridium at 0 (14th).
        string Held(GameSnapshot snapshot, Guid id) => snapshot.PlacedObjects.Single(o => o.Id == id).Output!;
        for (int i = 0; i < 3; i++) await world.NextDay();
        Assert.Equal("object_424", Held(await world.State(), cask));
        await world.NextDay();
        Assert.Equal("object_424@1", Held(await world.State(), cask));
        for (int i = 0; i < 3; i++) await world.NextDay();
        Assert.Equal("object_424@2", Held(await world.State(), cask));
        for (int i = 0; i < 6; i++) await world.NextDay();
        Assert.Equal("object_424@2", Held(await world.State(), cask));
        await world.NextDay();
        state = await world.State();
        Assert.Equal("object_424@4", Held(state, cask));
        // Wine ages 1 a day: silver on the 14th morning, at 42.
        Assert.Equal("object_348#object_398@1", Held(state, wineCask));

        await world.StandAt("Cellar", 6, 8);
        using (var taken = await world.Act("collect", cask, null))
            Assert.True(taken.IsSuccessStatusCode, await taken.Content.ReadAsStringAsync());
        // Early removal (a pickaxe on the cask) gives the wine at the quality it has reached.
        using (var early = await world.Act("pickup", wineCask, null))
            Assert.True(early.IsSuccessStatusCode, await early.Content.ReadAsStringAsync());
        state = await world.State();
        Assert.Contains(state.Inventory, stack => stack.ItemId == "object_424@4");
        Assert.Contains(state.Inventory, stack => stack.ItemId == "object_348#object_398@1");
        Assert.Null(state.PlacedObjects.Single(o => o.Id == wineCask).Output);
        Assert.Null(state.PlacedObjects.Single(o => o.Id == cask).Output);
    }
}
