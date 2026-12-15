using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

[Collection("Database")]
public sealed class FruitTreeTests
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

        public async Task StandAt(string location, int x, int y) =>
            (await Client.PostAsJsonAsync("/api/world/presence/sync",
                new { location, x = x + 0.5f, y = 0.5f - y, facingX = 0, facingY = -1 })).EnsureSuccessStatusCode();

        public async Task<HttpResponseMessage> Post(string action, string location, int x, int y,
            string? itemId = null, string? tool = null) =>
            await Client.PostAsJsonAsync("/api/game/fruit-trees/" + action,
                new FruitTreeRequest(Guid.NewGuid(), location, x, y, itemId, tool));

        public async Task<GameSnapshot> State() => (await Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
    }

    private static async Task<World> Start(string name)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-fruit-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "fruit.db"),
            "FruitTreeTestsSecret_2026_LongEnoughToSign");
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
        await world.Edit((state, progress) =>
        {
            state.BagSize = 36;
            state.InventoryJson = JsonSerializer.Serialize(new List<StackEntry>
            {
                new() { Slot = 0, ItemId = "axe", Amount = 1 },
                new() { Slot = 1, ItemId = "cherry_sapling", Amount = 3 },
                new() { Slot = 2, ItemId = "apple_sapling", Amount = 1 },
            });
            // The farm map's own grass (adopted as FarmDebris) occupies tiles like any terrain feature.
            progress.FarmDebris.Clear();
            progress.MarkerGrassAdopted = true;
        });
        return world;
    }

    [Fact]
    public async Task SaplingNeedsRoomAroundItAndIsConsumed()
    {
        using var world = await Start("fruitplanter");
        await world.StandAt("Farm", 60, 20);
        using (var town = await world.Post("plant", "Town", 60, 20, "cherry_sapling"))
            Assert.False(town.IsSuccessStatusCode);
        using (var notSapling = await world.Post("plant", "Farm", 60, 20, "axe"))
            Assert.False(notSapling.IsSuccessStatusCode);
        using (var planted = await world.Post("plant", "Farm", 60, 20, "cherry_sapling"))
            Assert.True(planted.IsSuccessStatusCode, await planted.Content.ReadAsStringAsync());
        var snapshot = await world.State();
        var tree = Assert.Single(snapshot.FruitTrees);
        Assert.Equal((628, 28, 0), (tree.Sapling, tree.DaysUntilMature, tree.GrowthStage));
        Assert.Equal(2, snapshot.Inventory.Single(s => s.ItemId == "cherry_sapling").Amount);

        // Object.placementAction: no other tree within two tiles.
        await world.StandAt("Farm", 62, 20);
        using (var close = await world.Post("plant", "Farm", 62, 20, "cherry_sapling"))
            Assert.False(close.IsSuccessStatusCode);
        // Not on tilled soil, and FruitTree.IsGrowthBlocked: nothing on the eight tiles around.
        await world.Edit((_, progress) =>
        {
            progress.FarmSoil[50 + 513 * 29] = new FarmSoilTile(50, 29);
            progress.PlacedObjects.Add(new PlacedObject(Guid.NewGuid(), "big_craftable_13", "Farm", 41, 31));
        });
        await world.StandAt("Farm", 50, 30);
        using (var soil = await world.Post("plant", "Farm", 50, 30, "cherry_sapling"))
            Assert.False(soil.IsSuccessStatusCode);
        await world.StandAt("Farm", 40, 30);
        using (var blocked = await world.Post("plant", "Farm", 40, 30, "cherry_sapling"))
            Assert.False(blocked.IsSuccessStatusCode);
        await world.StandAt("Farm", 30, 30);
        using (var far = await world.Post("plant", "Farm", 34, 30, "cherry_sapling"))
            Assert.False(far.IsSuccessStatusCode);

        // The Greenhouse takes trees on its floor and beds once the Pantry repaired it.
        await world.StandAt("Greenhouse", 2, 12);
        using (var broken = await world.Post("plant", "Greenhouse", 2, 12, "apple_sapling"))
            Assert.False(broken.IsSuccessStatusCode);
    }

    [Fact]
    public async Task TreeGrowsInTwentyEightDaysAndFruitsInSeasonWithQualityByAge()
    {
        using var world = await Start("fruitgrower");
        // Weeds, grass and stones the farm spawns overnight block a sapling's growth (FruitTree.IsGrowthBlocked):
        // clear them before each night so only this test's own neighbours count.
        async Task Night(int day)
        {
            await world.Edit((_, progress) => progress.FarmDebris.Clear());
            (await world.Client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day)))
                .EnsureSuccessStatusCode();
        }
        await world.StandAt("Farm", 60, 20);
        using (var planted = await world.Post("plant", "Farm", 60, 20, "cherry_sapling"))
            Assert.True(planted.IsSuccessStatusCode, await planted.Content.ReadAsStringAsync());
        // Day 1 is spring: one morning lowers the count, stage follows the 7-day steps.
        await world.Edit((_, progress) => progress.FruitTrees[0] = progress.FruitTrees[0] with { DaysUntilMature = 8 });
        await Night(2);
        var tree = (await world.State()).FruitTrees.Single();
        Assert.Equal((7, 3, 0), (tree.DaysUntilMature, tree.GrowthStage, tree.FruitsOnTree));

        // Growth stops when a neighbour tile is taken.
        await world.Edit((_, progress) =>
            progress.PlacedObjects.Add(new PlacedObject(Guid.NewGuid(), "big_craftable_13", "Farm", 61, 21)));
        await Night(3);
        Assert.Equal(7, (await world.State()).FruitTrees.Single().DaysUntilMature);
        await world.Edit((_, progress) => progress.PlacedObjects.Clear());

        // Mature in spring: one cherry a day, up to three.
        await world.Edit((_, progress) => progress.FruitTrees[0] = progress.FruitTrees[0] with { DaysUntilMature = 1 });
        for (int day = 4; day <= 8; day++)
            await Night(day);
        tree = (await world.State()).FruitTrees.Single();
        Assert.Equal((4, 3), (tree.GrowthStage, tree.FruitsOnTree));

        // Three years after maturing (daysUntilMature -336 or less) the fruit is iridium.
        await world.Edit((_, progress) => progress.FruitTrees[0] = progress.FruitTrees[0] with { DaysUntilMature = -340 });
        using (var shaken = await world.Post("shake", "Farm", 60, 20))
            Assert.True(shaken.IsSuccessStatusCode, await shaken.Content.ReadAsStringAsync());
        var after = await world.State();
        Assert.Equal(3, after.Inventory.Single(s => s.ItemId == "object_638@4").Amount);
        Assert.Equal(0, after.FruitTrees.Single().FruitsOnTree);
        Assert.Equal(1, GameStateEndpoints.FruitQuality(tree with { DaysUntilMature = -112 }));
        Assert.Equal(2, GameStateEndpoints.FruitQuality(tree with { DaysUntilMature = -224 }));
        Assert.Equal(0, GameStateEndpoints.FruitQuality(tree with { DaysUntilMature = -111 }));

        // Out of season (summer) a cherry tree bears nothing, and the season change drops its fruit.
        await world.Edit((_, progress) => progress.FruitTrees[0] = progress.FruitTrees[0] with { FruitsOnTree = 2 });
        await world.Edit((state, _) => state.GameDay = 28);
        (await world.Client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), 29)))
            .EnsureSuccessStatusCode();
        Assert.Equal(0, (await world.State()).FruitTrees.Single().FruitsOnTree);
    }

    [Fact]
    public async Task AxeFellsTreeToStumpThenRemovesItWithoutReturningTheSapling()
    {
        using var world = await Start("fruitchopper");
        await world.StandAt("Farm", 60, 20);
        await world.Edit((_, progress) => progress.FruitTrees.Add(
            new FruitTreeState("Farm", 60, 20, 633, DaysUntilMature: -5, GrowthStage: 4, FruitsOnTree: 2)));
        // Basic axe: 1 damage a chop, 10 health; the first chop also drops the fruit.
        for (int chop = 0; chop < 10; chop++)
            using (var hit = await world.Post("chop", "Farm", 60, 20, tool: "axe"))
                Assert.True(hit.IsSuccessStatusCode, await hit.Content.ReadAsStringAsync());
        var snapshot = await world.State();
        var stump = snapshot.FruitTrees.Single();
        Assert.True(stump.Stump);
        Assert.Equal(5f, stump.Health);
        Assert.Equal(2, snapshot.Inventory.Single(s => s.ItemId == "object_613").Amount);
        Assert.Equal(12, snapshot.Inventory.Where(s => s.ItemId == "wood").Sum(s => s.Amount));
        Assert.Equal(10, snapshot.Inventory.Where(s => s.ItemId == "object_92").Sum(s => s.Amount));
        for (int chop = 0; chop < 5; chop++)
            using (var hit = await world.Post("chop", "Farm", 60, 20, tool: "axe"))
                Assert.True(hit.IsSuccessStatusCode, await hit.Content.ReadAsStringAsync());
        snapshot = await world.State();
        Assert.Empty(snapshot.FruitTrees);
        Assert.Equal(17, snapshot.Inventory.Where(s => s.ItemId == "wood").Sum(s => s.Amount));
        Assert.Equal(11, snapshot.Inventory.Where(s => s.ItemId == "object_92").Sum(s => s.Amount));
        Assert.DoesNotContain(snapshot.Inventory, s => s.ItemId == "apple_sapling" && s.Amount > 1);

        // A young tree is pulled up in one blow.
        await world.Edit((_, progress) => progress.FruitTrees.Add(new FruitTreeState("Farm", 60, 20, 628, DaysUntilMature: 20, GrowthStage: 1)));
        using (var young = await world.Post("chop", "Farm", 60, 20, tool: "axe"))
            Assert.True(young.IsSuccessStatusCode, await young.Content.ReadAsStringAsync());
        Assert.Empty((await world.State()).FruitTrees);
    }

    [Fact]
    public async Task StruckTreeBearsCoalAndWhatTheBagCannotHoldFallsOnTheGround()
    {
        using var world = await Start("fruitstruck");
        // In the Greenhouse, so no new strike can land on it while the days pass.
        await world.StandAt("Greenhouse", 10, 12);
        // A mature cherry tree struck by lightning (struckByLightningCountdown 4).
        await world.Edit((state, progress) =>
        {
            state.GameDay = 29;
            progress.FruitTrees.Add(new FruitTreeState("Greenhouse", 10, 12, 628, DaysUntilMature: -5, GrowthStage: 4,
                LightningDays: 4));
        });
        (await world.Client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), 30)))
            .EnsureSuccessStatusCode();
        var tree = (await world.State()).FruitTrees.Single();
        // While the countdown runs the tree bears coal.
        Assert.Equal((3, 1), (tree.LightningDays, tree.FruitsOnTree));

        // A full bag: the coal falls by the tree instead of staying on it.
        await world.Edit((state, _) =>
        {
            state.BagSize = 36;
            state.InventoryJson = JsonSerializer.Serialize(Enumerable.Range(0, 36)
                .Select(slot => new StackEntry { Slot = slot, ItemId = "wood", Amount = 999 }).ToList());
        });
        using (var shaken = await world.Post("shake", "Greenhouse", 10, 12))
            Assert.True(shaken.IsSuccessStatusCode, await shaken.Content.ReadAsStringAsync());
        var after = await world.State();
        Assert.Equal(0, after.FruitTrees.Single().FruitsOnTree);
        var drop = Assert.Single(after.FruitTreeDrops);
        Assert.Equal(("coal", 1), (drop.ItemId, drop.Amount));
        using (var full = await world.Post("pickup", "Greenhouse", 10, 12))
            Assert.False(full.IsSuccessStatusCode);

        // Room again: picking it up puts it in the bag.
        await world.Edit((state, _) => state.InventoryJson = "[]");
        using (var picked = await world.Post("pickup", "Greenhouse", 10, 12))
            Assert.True(picked.IsSuccessStatusCode, await picked.Content.ReadAsStringAsync());
        after = await world.State();
        Assert.Empty(after.FruitTreeDrops);
        Assert.Single(after.Inventory, stack => stack.ItemId == "coal" && stack.Amount == 1);

        // Items left on the ground are gone the next morning; when the countdown ends the coal goes
        // and the tree bears fruit again (always in season in the Greenhouse).
        await world.Edit((_, progress) => progress.FruitTreeDrops.Add(new FruitTreeDrop("Greenhouse", 10, 12, "wood", 3)));
        for (int day = 31; day <= 33; day++)
            (await world.Client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day)))
                .EnsureSuccessStatusCode();
        after = await world.State();
        Assert.Empty(after.FruitTreeDrops);
        Assert.Equal((0, 1), (after.FruitTrees.Single().LightningDays, after.FruitTrees.Single().FruitsOnTree));
    }

    [Fact]
    public async Task BombsHurtMatureTreesAndDestroyYoungOnes()
    {
        using var world = await Start("fruitbomb");
        await world.StandAt("Farm", 60, 20);
        await world.Edit((state, progress) =>
        {
            state.InventoryJson = JsonSerializer.Serialize(new List<StackEntry>
            {
                new() { Slot = 0, ItemId = "object_287", Amount = 1 },
            });
            progress.FruitTrees.Add(new FruitTreeState("Farm", 60, 20, 628, DaysUntilMature: -5, GrowthStage: 4,
                FruitsOnTree: 2));
            progress.FruitTrees.Add(new FruitTreeState("Farm", 64, 20, 629));
            progress.FruitTrees.Add(new FruitTreeState("Farm", 70, 20, 630));
        });
        // A Bomb (radius 5): GameLocation.explode hits trees in its square for radius / 2 = 2.
        using (var bomb = await world.Client.PostAsJsonAsync("/api/game/objects/bomb",
                   new ObjectActionRequest(Guid.NewGuid(), null, "object_287", 600, "Farm", 60, 20)))
            Assert.True(bomb.IsSuccessStatusCode, await bomb.Content.ReadAsStringAsync());
        var after = await world.State();
        var mature = after.FruitTrees.Single(tree => tree.X == 60);
        Assert.Equal((8f, 0), (mature.Health, mature.FruitsOnTree));
        // Its fruit is shaken onto the ground; the sapling in range is gone, the one outside stays.
        Assert.Single(after.FruitTreeDrops, drop => drop.ItemId == "object_638" && drop.Amount == 2);
        Assert.DoesNotContain(after.FruitTrees, tree => tree.X == 64);
        Assert.Contains(after.FruitTrees, tree => tree.X == 70);
    }
}
