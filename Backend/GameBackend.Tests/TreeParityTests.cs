using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Parity audit module 3 (Tree.cs, FruitTree.cs, ResourceClump.cs, Object.cs stones and weeds,
/// GameLocation.breakStone, Debris / createRadialDebris).
/// </summary>
[Collection("Database")]
public sealed class TreeParityTests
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
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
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

        public async Task<GameSnapshot> Clear(string location, int x, int y, string kind, bool stump)
        {
            using var response = await Client.PostAsJsonAsync("/api/game/resources/clear",
                new NaturalResourceRequest(Guid.NewGuid(), location, x, y, kind, stump));
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
        }

        public async Task<HttpResponseMessage> Fruit(string action, int x, int y, string? tool = null) =>
            await Client.PostAsJsonAsync("/api/game/fruit-trees/" + action,
                new FruitTreeRequest(Guid.NewGuid(), "Farm", x, y, null, tool));

        public async Task<GameSnapshot> Night(int day)
        {
            using var response = await Client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day));
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
        }

        public async Task<GameSnapshot> State() => (await Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
    }

    /// <summary>breakStone's 5 Mining experience when the stone's coal roll hits (BreakStoneForCoal).</summary>
    private static int CoalExperience(World world, GameSnapshot state, int x, int y)
    {
        double bonus = DailyLuck.For(world.UserId, state.GameDay) / 2.0 +
                       GameProgression.LevelFromExperience(state.SkillExperience[3]) * 0.005;
        return GameStateEndpoints.StoneCoalRolls(world.UserId, state.GameDay, x, y, bonus, false).Experience ? 5 : 0;
    }

    private static async Task<World> Start(string name)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-trees-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "trees.db"),
            "TreeParityTestsSecret_2026_LongEnoughToSign");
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
                new() { Slot = 1, ItemId = "pickaxe", Amount = 1 },
            });
            // Only what each test puts on the farm.
            progress.FarmDebris.Clear();
            progress.MarkerGrassAdopted = true;
        });
        return world;
    }

    [Fact]
    public void ClearingExperienceFollowsTheOriginal()
    {
        // Tree.performTreeFall: Foraging 12 for the fall, 1 for the stump; saplings and seeds none.
        Assert.Equal(12, GameStateEndpoints.ClearingExperience("tree", 5, out int skill));
        Assert.Equal(2, skill);
        Assert.Equal(1, GameStateEndpoints.ClearingExperience("tree", -1, out _));
        Assert.Equal(0, GameStateEndpoints.ClearingExperience("tree", 3, out _));
        Assert.Equal(0, GameStateEndpoints.ClearingExperience("tree", 0, out _));
        // ResourceClump: stump and hollow log Foraging 25, boulder nothing.
        Assert.Equal(25, GameStateEndpoints.ClearingExperience("stump", 0, out _));
        Assert.Equal(25, GameStateEndpoints.ClearingExperience("log", 0, out _));
        Assert.Equal(0, GameStateEndpoints.ClearingExperience("boulder", 0, out _));
        // GameLocation.breakStone: Mining 1 for a farm stone; weeds, twigs and grass nothing.
        Assert.Equal(1, GameStateEndpoints.ClearingExperience("stone", 0, out skill));
        Assert.Equal(3, skill);
        Assert.Equal(0, GameStateEndpoints.ClearingExperience("weed", 0, out _));
        Assert.Equal(0, GameStateEndpoints.ClearingExperience("twig", 0, out _));
        Assert.Equal(0, GameStateEndpoints.ClearingExperience("grass", 0, out _));
    }

    [Fact]
    public async Task ExperienceComesFromClearingNotFromPickingUp()
    {
        using var world = await Start("treefeller");
        await world.Edit((_, progress) =>
        {
            progress.FarmDebris.Add(new FarmDebrisState { X = 40, Y = 30, Kind = "tree", Index = 1, Stage = 5 });
            progress.FarmDebris.Add(new FarmDebrisState { X = 42, Y = 30, Kind = "stone", Index = 343 });
            progress.FarmDebris.Add(new FarmDebrisState { X = 44, Y = 30, Kind = "weed", Index = 674 });
            progress.FarmDebris.Add(new FarmDebrisState { X = 46, Y = 30, Kind = "tree", Index = 2, Stage = 3 });
        });
        await world.StandAt("Farm", 42, 30);
        var start = await world.State();
        int foraging = start.SkillExperience[2], mining = start.SkillExperience[3];

        var fell = await world.Clear("Farm", 40, 30, "tree", stump: true);
        Assert.Equal(foraging + 12, fell.SkillExperience[2]);
        Assert.Contains(fell.FarmDebris, d => d.X == 40 && d.Stump);
        var stump = await world.Clear("Farm", 40, 30, "tree", stump: false);
        Assert.Equal(foraging + 13, stump.SkillExperience[2]);
        var stone = await world.Clear("Farm", 42, 30, "stone", stump: false);
        mining += CoalExperience(world, start, 42, 30);
        Assert.Equal(mining + 1, stone.SkillExperience[3]);
        await world.StandAt("Farm", 45, 30);
        var weed = await world.Clear("Farm", 44, 30, "weed", stump: false);
        var bush = await world.Clear("Farm", 46, 30, "tree", stump: false);
        Assert.Equal(foraging + 13, bush.SkillExperience[2]);
        Assert.Equal(mining + 1, bush.SkillExperience[3]);

        // The wood and stone picked up afterwards give no experience.
        using (var collect = await world.Client.PostAsJsonAsync("/api/game/resources/collect",
            new CollectResourceRequest(Guid.NewGuid(), "Farm", 40, 30, "wood", 12)))
            Assert.True(collect.IsSuccessStatusCode, await collect.Content.ReadAsStringAsync());
        using (var collect = await world.Client.PostAsJsonAsync("/api/game/resources/collect",
            new CollectResourceRequest(Guid.NewGuid(), "Farm", 42, 30, "stone", 1)))
            Assert.True(collect.IsSuccessStatusCode, await collect.Content.ReadAsStringAsync());
        // Tree seeds (308 + type) and a farm stone's geode can be picked up.
        using (var seeds = await world.Client.PostAsJsonAsync("/api/game/resources/collect",
            new CollectResourceRequest(Guid.NewGuid(), "Farm", 40, 30, "object_309", 2)))
            Assert.True(seeds.IsSuccessStatusCode, await seeds.Content.ReadAsStringAsync());
        using (var geode = await world.Client.PostAsJsonAsync("/api/game/resources/collect",
            new CollectResourceRequest(Guid.NewGuid(), "Farm", 42, 30, "object_535", 1)))
            Assert.True(geode.IsSuccessStatusCode, await geode.Content.ReadAsStringAsync());
        var after = await world.State();
        Assert.Equal(foraging + 13, after.SkillExperience[2]);
        Assert.Equal(mining + 1, after.SkillExperience[3]);
    }

    [Fact]
    public async Task MapStumpsLogsAndStonesStayClearedAndGiveTheirExperience()
    {
        using var world = await Start("clumpbreaker");
        await world.StandAt("Farm", 20, 20);
        var start = await world.State();
        var stump = await world.Clear("Farm", 20, 20, "stump", stump: false);
        Assert.Equal(start.SkillExperience[2] + 25, stump.SkillExperience[2]);
        var stone = await world.Clear("Farm", 21, 21, "stone", stump: false);
        Assert.Equal(start.SkillExperience[3] + 1 + CoalExperience(world, start, 21, 21), stone.SkillExperience[3]);
        // Paths 16-21 never come back: the change has no regrow day.
        await world.Edit((_, progress) =>
        {
            Assert.Equal(int.MaxValue, progress.NaturalResources["Farm:20:20"].RegrowDay);
            Assert.Equal(int.MaxValue, progress.NaturalResources["Farm:21:21"].RegrowDay);
        });
        using var again = await world.Client.PostAsJsonAsync("/api/game/resources/clear",
            new NaturalResourceRequest(Guid.NewGuid(), "Farm", 20, 20, "stump", false));
        Assert.False(again.IsSuccessStatusCode);
    }

    [Fact]
    public async Task FruitTreeChopsGiveNoChipWood()
    {
        using var world = await Start("fruitchips");
        await world.Edit((state, progress) =>
        {
            state.InventoryJson = JsonSerializer.Serialize(new List<StackEntry>
            {
                new() { Slot = 0, ItemId = "tool_IridiumAxe", Amount = 1 },
            });
            progress.FruitTrees.Add(new FruitTreeState("Farm", 60, 20, 628, DaysUntilMature: 0, GrowthStage: 4));
            progress.FruitTrees.Add(new FruitTreeState("Farm", 30, 20, 628, DaysUntilMature: 5, GrowthStage: 3));
        });
        int Wood(GameSnapshot s) => s.Inventory.Where(x => x.ItemId == "wood").Sum(x => x.Amount);

        // One iridium chop on a grown tree: 5 damage, no wood yet (the chips are not items).
        await world.StandAt("Farm", 60, 21);
        using (var hit = await world.Fruit("chop", 60, 20, "axe"))
            Assert.True(hit.IsSuccessStatusCode, await hit.Content.ReadAsStringAsync());
        var first = await world.State();
        Assert.Equal(0, Wood(first));
        Assert.Equal(5f, first.FruitTrees.Single(t => t.X == 60).Health);
        // The second chop fells it: 12 wood and 10 sap only.
        using (var hit = await world.Fruit("chop", 60, 20, "axe"))
            Assert.True(hit.IsSuccessStatusCode, await hit.Content.ReadAsStringAsync());
        var felled = await world.State();
        Assert.Equal(12, Wood(felled));
        Assert.Equal(10, felled.Inventory.Where(x => x.ItemId == "object_92").Sum(x => x.Amount));

        // A stage-3 tree falls to one iridium chop (10 damage) without the 20-30 flying chips:
        // only createDebris' few pieces (Random < 10 * 0.08 + Foraging / 200 each).
        await world.StandAt("Farm", 30, 21);
        using (var hit = await world.Fruit("chop", 30, 20, "axe"))
            Assert.True(hit.IsSuccessStatusCode, await hit.Content.ReadAsStringAsync());
        var young = await world.State();
        Assert.DoesNotContain(young.FruitTrees, t => t.X == 30);

        // How much wood is told with the plain axe (2 damage, 0.16 a piece): with the iridium one's 0.8 a piece, luck alone
        // gives 20 or more once in 87 trees.
        await world.Edit((state, progress) =>
        {
            state.InventoryJson = JsonSerializer.Serialize(new List<StackEntry>
            {
                new() { Slot = 0, ItemId = "axe", Amount = 1 },
            });
            progress.FruitTrees.Add(new FruitTreeState("Farm", 30, 20, 628, DaysUntilMature: 5, GrowthStage: 3));
        });
        for (int chop = 0; chop < 5; chop++)
        {
            Assert.Contains((await world.State()).FruitTrees, t => t.X == 30);
            using var hit = await world.Fruit("chop", 30, 20, "axe");
            Assert.True(hit.IsSuccessStatusCode, await hit.Content.ReadAsStringAsync());
        }
        young = await world.State();
        Assert.DoesNotContain(young.FruitTrees, t => t.X == 30);
        Assert.InRange(Wood(young), 0, 19);
    }

    [Fact]
    public async Task FarmDebrisBlocksFruitTreeGrowth()
    {
        using var world = await Start("fruitweeds");
        await world.Edit((_, progress) =>
        {
            progress.FruitTrees.Add(new FruitTreeState("Farm", 60, 20, 628, DaysUntilMature: 20, GrowthStage: 1));
            progress.FarmDebris.Add(new FarmDebrisState { X = 61, Y = 21, Kind = "weed", Index = 674 });
        });
        var start = await world.State();
        var night = await world.Night(start.GameDay + 1);
        Assert.Equal(20, night.FruitTrees.Single().DaysUntilMature);
        // Planting next to a stone is refused too (UI:FruitTree_PlacementWarning).
        await world.Edit((state, progress) =>
        {
            progress.FarmDebris.Add(new FarmDebrisState { X = 31, Y = 30, Kind = "stone", Index = 343 });
            state.InventoryJson = JsonSerializer.Serialize(new List<StackEntry> { new() { Slot = 0, ItemId = "cherry_sapling", Amount = 1 } });
        });
        await world.StandAt("Farm", 30, 30);
        using var blocked = await world.Client.PostAsJsonAsync("/api/game/fruit-trees/plant",
            new FruitTreeRequest(Guid.NewGuid(), "Farm", 30, 30, "cherry_sapling"));
        Assert.False(blocked.IsSuccessStatusCode);
    }

    [Fact]
    public async Task GrassGainsBladesOvernightOutsideWinter()
    {
        using var world = await Start("grassgrower");
        await world.Edit((_, progress) =>
            progress.FarmDebris.Add(new FarmDebrisState { X = 63, Y = 21, Kind = "grass", Stage = 1 }));
        var start = await world.State();
        var night = await world.Night(start.GameDay + 1);
        // Grass.dayUpdate: 1 + 1..3, at most 4.
        Assert.InRange(night.FarmDebris.Single(d => d.X == 63 && d.Y == 21).Stage, 2, 4);
    }

    [Fact]
    public async Task WildTreesSpreadSeedsAndAGrownNeighbourHoldsBackStageFour()
    {
        using var world = await Start("treeseeds");
        int day = (await world.State()).GameDay;
        bool spread = false;
        // Up to 120 nights (0.85^120: about one run in 300 million would see no seed at all).
        for (int i = 0; i < 120 && !spread; i++)
        {
            // Every night the farm holds only a grown oak in open farm land and a stage-4 tree right
            // next to it: the start farm's own wild trees and debris (and the month-start scatter)
            // would otherwise drop seeds of their own, or stand on these tiles.
            await world.Edit((_, progress) =>
            {
                progress.FarmDebris.Clear();
                progress.FarmDebris.Add(new FarmDebrisState { X = 63, Y = 21, Kind = "tree", Index = 1, Stage = 5 });
                progress.FarmDebris.Add(new FarmDebrisState { X = 64, Y = 21, Kind = "tree", Index = 2, Stage = 4 });
            });
            var state = await world.Night(++day);
            var neighbour = state.FarmDebris.Single(d => d.X == 64 && d.Y == 21);
            Assert.Equal(4, neighbour.Stage);
            Assert.Equal(5, state.FarmDebris.Single(d => d.X == 63 && d.Y == 21).Stage);
            // Day 1 of a month also scatters new debris (wild trees too) anywhere on the farm.
            if ((day - 1) % 28 == 0) continue;
            foreach (var seed in state.FarmDebris.Where(d => d.Kind == "tree" && !(d.Y == 21 && d.X is 63 or 64)))
            {
                spread = true;
                Assert.Equal(1, seed.Index);
                Assert.Equal(0, seed.Stage);
                Assert.InRange(seed.X, 60, 66);
                Assert.InRange(seed.Y, 18, 24);
            }
        }
        Assert.True(spread, "a grown tree spreads a seed at 15% a night");
    }

    private async Task<HttpResponseMessage> FarmerShake(World world, string location, int x, int y, int type) =>
        await world.Client.PostAsJsonAsync("/api/game/trees/shake", new CritterTreeShakeRequest(Guid.NewGuid(), location, x, y, type));

    [Fact]
    public async Task TheFarmerShakesATreesSeedLooseOnlyAtTheTreeAndNotFromATappedTree()
    {
        using var world = await Start("treeshaker");
        int day = (await world.State()).GameDay;
        var seeded = Enumerable.Range(0, 512)
            .Where(x => GameStateEndpoints.TreeHasSeed(world.UserId, day, $"Forest:{x}:20")).ToList();
        Assert.True(seeded.Count >= 3);
        int oak = seeded[0], tapped = seeded[1], far = seeded[2];

        // Tree.performUseAction -> Tree.shake: the action button drops today's seed by the tree, once.
        await world.StandAt("Forest", oak, 21);
        using (var shook = await FarmerShake(world, "Forest", oak, 20, 1))
            Assert.True(shook.IsSuccessStatusCode, await shook.Content.ReadAsStringAsync());
        Assert.Equal(new FruitTreeDrop("Forest", oak, 20, "object_309", 1), Assert.Single((await world.State()).FruitTreeDrops));
        (await FarmerShake(world, "Forest", oak, 20, 1)).EnsureSuccessStatusCode();
        Assert.Equal(1, Assert.Single((await world.State()).FruitTreeDrops).Amount);

        // A tree with a tapper on it is not shaken.
        await world.Edit((_, progress) =>
            progress.PlacedObjects.Add(new PlacedObject(Guid.NewGuid(), "big_craftable_105", "Forest", tapped, 20)));
        await world.StandAt("Forest", tapped, 21);
        (await FarmerShake(world, "Forest", tapped, 20, 2)).EnsureSuccessStatusCode();
        Assert.Single((await world.State()).FruitTreeDrops);

        // The farmer has to be at the tree (a squirrel's twelve tiles do not count for the farmer).
        await world.StandAt("Forest", far, 28);
        Assert.False((await FarmerShake(world, "Forest", far, 20, 3)).IsSuccessStatusCode);
        Assert.Single((await world.State()).FruitTreeDrops);
    }

    [Fact]
    public async Task BreakingAStoneRollsCoalAndItsExperienceOnTheServer()
    {
        // GameLocation.breakStone: the Prospector's 5% roll, then 5% for Coal with 5 Mining experience.
        var user = Guid.NewGuid();
        var plain = Enumerable.Range(0, 400).Select(x => GameStateEndpoints.StoneCoalRolls(user, 5, x, 30, 0, false)).ToList();
        Assert.InRange(plain.Count(r => r.Experience), 5, 45);
        Assert.All(plain, r => Assert.Equal(r.Experience ? 1 : 0, r.Coal));
        var prospector = Enumerable.Range(0, 400).Select(x => GameStateEndpoints.StoneCoalRolls(user, 5, x, 30, 0, true)).ToList();
        Assert.True(prospector.Sum(r => r.Coal) > plain.Sum(r => r.Coal));
        // The same stone on the same day always rolls the same.
        Assert.Equal(GameStateEndpoints.StoneCoalRolls(user, 5, 7, 30, 0.05, true), GameStateEndpoints.StoneCoalRolls(user, 5, 7, 30, 0.05, true));

        using var world = await Start("coalbreaker");
        var start = await world.State();
        int day = start.GameDay;
        double bonus = DailyLuck.For(world.UserId, day) / 2.0 + GameProgression.LevelFromExperience(start.SkillExperience[3]) * 0.005;
        var columns = Enumerable.Range(30, 40).ToList();
        int lucky = columns.First(x => GameStateEndpoints.StoneCoalRolls(world.UserId, day, x, 40, bonus, false).Experience);
        int plainStone = columns.First(x => !GameStateEndpoints.StoneCoalRolls(world.UserId, day, x, 40, bonus, false).Experience);
        await world.Edit((_, progress) =>
        {
            progress.FarmDebris.Add(new FarmDebrisState { X = lucky, Y = 40, Kind = "stone", Index = 343 });
            progress.FarmDebris.Add(new FarmDebrisState { X = plainStone, Y = 40, Kind = "stone", Index = 450 });
        });
        await world.StandAt("Farm", lucky, 40);
        var hit = await world.Clear("Farm", lucky, 40, "stone", stump: false);
        Assert.Equal(start.SkillExperience[3] + 1 + 5, hit.SkillExperience[3]);
        Assert.Equal(new FruitTreeDrop("Farm", lucky, 40, "coal", 1), Assert.Single(hit.FruitTreeDrops));
        await world.StandAt("Farm", plainStone, 40);
        var miss = await world.Clear("Farm", plainStone, 40, "stone", stump: false);
        Assert.Equal(start.SkillExperience[3] + 1 + 5 + 1, miss.SkillExperience[3]);
        Assert.Single(miss.FruitTreeDrops);
        Assert.DoesNotContain(miss.FruitTreeDrops, d => d.X == plainStone);
    }

    [Fact]
    public async Task ABlockedFruitTreeNamesItsFruitInTheMorning()
    {
        using var world = await Start("fruitwarning");
        await world.Edit((_, progress) =>
        {
            progress.FruitTrees.Add(new FruitTreeState("Farm", 60, 20, 629, DaysUntilMature: 20, GrowthStage: 1));
            progress.FarmDebris.Add(new FarmDebrisState { X = 61, Y = 20, Kind = "stone", Index = 343 });
        });
        int day = (await world.State()).GameDay;
        var night = await world.Night(day + 1);
        // FruitTree.dayUpdate: "UI:FruitTree_Warning" with the fruit's name (Apricot).
        Assert.Equal(new FruitTreeWarning(day + 1, "object_634"), night.FruitTreeWarning);
        // Cleared, the tree grows again and the next morning has no warning.
        await world.Edit((_, progress) => progress.FarmDebris.Clear());
        night = await world.Night(day + 2);
        Assert.Null(night.FruitTreeWarning);
        Assert.Equal(19, night.FruitTrees.Single().DaysUntilMature);
    }
}
