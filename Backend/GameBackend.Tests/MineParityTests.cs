using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Parity of the mines with MineShaft.cs, GameLocation.breakStone and Event.command_minedeath (1.5).</summary>
[Collection("Database")]
public sealed class MineParityTests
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

        public async Task Edit(Action<PlayerState> change)
        {
            using var scope = Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            var state = await db.PlayerStates.SingleAsync(s => s.UserId == UserId);
            change(state);
            await db.SaveChangesAsync();
        }

        public async Task StandAt(string location, int x, int y) =>
            (await Client.PostAsJsonAsync("/api/world/presence/sync",
                new { location, x = x + 0.5f, y = 0.5f - y, facingX = 0, facingY = -1 })).EnsureSuccessStatusCode();

        public Task<HttpResponseMessage> BreakStone(int floor, int visit, int x, int y, int index, bool bonus) =>
            Client.PostAsJsonAsync("/api/game/mine/stone",
                new MineStoneRequest(Guid.NewGuid(), floor, visit, x, y, index, bonus));

        public async Task<int> MiningExperience() =>
            (await Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!.SkillExperience[3];
    }

    private static async Task<World> Start(string name)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-mines-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "mines.db"),
            "MineParityTestsSecret_2026_LongEnoughToSign");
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
        return new World { Directory = directory, Factory = factory, Client = client, UserId = userId };
    }

    [Fact]
    public void StoneExperienceFollowsBreakStone()
    {
        // Ordinary stones give nothing unless checkStoneForItems' ore roll comes up (5).
        Assert.Equal(0, GameStateEndpoints.MineStoneExperience(32, false));
        Assert.Equal(5, GameStateEndpoints.MineStoneExperience(38, true));
        // Ore nodes: copper 5, iron 12, gold 18, iridium 50; the 668/670 stones 3, 4 with their coal.
        Assert.Equal(5, GameStateEndpoints.MineStoneExperience(751, false));
        Assert.Equal(12, GameStateEndpoints.MineStoneExperience(290, false));
        Assert.Equal(18, GameStateEndpoints.MineStoneExperience(764, false));
        Assert.Equal(50, GameStateEndpoints.MineStoneExperience(765, false));
        Assert.Equal(3, GameStateEndpoints.MineStoneExperience(668, false));
        Assert.Equal(4, GameStateEndpoints.MineStoneExperience(670, true));
        // Gem nodes: diamond 150, amethyst 16; the Geologist's second gem sets 100 / 8 instead.
        Assert.Equal(150, GameStateEndpoints.MineStoneExperience(2, false));
        Assert.Equal(100, GameStateEndpoints.MineStoneExperience(2, true));
        Assert.Equal(16, GameStateEndpoints.MineStoneExperience(8, false));
        Assert.Equal(8, GameStateEndpoints.MineStoneExperience(8, true));
        // Mystic stone 50.
        Assert.Equal(50, GameStateEndpoints.MineStoneExperience(46, false));
    }

    [Fact]
    public async Task BrokenStoneGivesMiningExperienceOncePerTileAndVisit()
    {
        using var world = await Start("minestones");
        await world.Edit(state => { state.GameDay = 6; state.DeepestMineFloor = 12; });
        await world.StandAt("12", 10, 10);
        int before = await world.MiningExperience();
        Assert.Equal(HttpStatusCode.OK, (await world.BreakStone(12, 77, 10, 10, 290, false)).StatusCode);
        Assert.Equal(before + 12, await world.MiningExperience());
        // The same stone of the same visit counts once.
        Assert.Equal(HttpStatusCode.BadRequest, (await world.BreakStone(12, 77, 10, 10, 290, false)).StatusCode);
        // An ordinary stone with no ore roll gives nothing; a stone out of reach is refused.
        Assert.Equal(HttpStatusCode.OK, (await world.BreakStone(12, 77, 11, 10, 32, false)).StatusCode);
        Assert.Equal(before + 12, await world.MiningExperience());
        Assert.Equal(HttpStatusCode.BadRequest, (await world.BreakStone(12, 77, 40, 40, 765, false)).StatusCode);
        // Picking up a mine drop no longer gives Mining experience of its own.
        Assert.Equal(HttpStatusCode.OK, (await world.Client.PostAsJsonAsync("/api/game/resources/collect",
            new { requestId = Guid.NewGuid(), location = "12", tileX = 10, tileY = 10, itemId = "stone",
                amount = 1, visit = 77 })).StatusCode);
        Assert.Equal(before + 12, await world.MiningExperience());
    }

    [Fact]
    public async Task TreasureChestsAreOnlyOnTheOriginalFloors()
    {
        using var world = await Start("minechests");
        await world.Edit(state => { state.GameDay = 6; state.DeepestMineFloor = 15; });
        // addLevelChests: floor 5 completes a quest, floor 15 has nothing; floor 10 holds the Leather Boots.
        foreach (int floor in new[] { 5, 15 })
        {
            await world.StandAt(floor.ToString(), 9, 9);
            using var none = await world.Client.PostAsJsonAsync("/api/game/mine/treasure",
                new MineTreasureRequest(Guid.NewGuid(), floor));
            Assert.Equal(HttpStatusCode.BadRequest, none.StatusCode);
        }
        await world.StandAt("10", 9, 9);
        using var boots = await world.Client.PostAsJsonAsync("/api/game/mine/treasure",
            new MineTreasureRequest(Guid.NewGuid(), 10));
        Assert.Equal(HttpStatusCode.OK, boots.StatusCode);
        var state = (await world.Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
        Assert.Contains(state.Inventory, stack => stack.ItemId == "boot_506");
    }

    [Fact]
    public void KnockoutKeepsToolsSlingshotsAndTheScythe()
    {
        using var factory = DatabaseTestServer.Create(Path.Combine(Path.GetTempPath(),
            "doan-mine-catalog-" + Guid.NewGuid().ToString("N") + ".db"), "MineParityTestsSecret_2026_LongEnoughToSign");
        var catalog = factory.Services.GetRequiredService<IItemCatalog>();
        bool Lose(string id) => GameStateEndpoints.CanLoseInMine(new StackEntry { ItemId = id, Amount = 1 }, catalog);
        Assert.True(Lose("stone"));
        foreach (string id in new[] { "pickaxe", "tool_MilkPail", "tool_Shears", "tool_Pan", "rod_training",
                     "weapon_32", "weapon_33", "weapon_47", "weapon_4", "object_516" })
            Assert.False(Lose(id), id);
    }

    [Fact]
    public void BarrelsFollowReleaseContents()
    {
        var rock = new HashSet<string> { "object_382", "object_378", "object_390", "object_388", "object_80",
            "object_92", "object_370", "object_770", "object_78", "object_535", "object_66", "object_68", "object_709" };
        var frost = new HashSet<string> { "object_382", "object_380", "object_378", "object_388", "object_84",
            "object_92", "object_371", "object_390", "object_770", "object_78", "object_536", "object_62", "object_70",
            "object_709" };
        var dark = new HashSet<string> { "object_382", "object_384", "object_380", "object_378", "object_390",
            "object_388", "object_881", "object_78", "object_537", "object_82", "object_60", "object_64", "object_709",
            "object_749", "object_688" };
        int empty = 0, tries = 0;
        var random = new Random(5);
        for (int x = 0; x < 40; x++)
        for (int y = 0; y < 40; y++)
        {
            foreach (var (floor, allowed) in new[] { (12, rock), (55, frost), (95, dark) })
            {
                var finds = GameStateEndpoints.BarrelContents(floor, x, y, 9, floor == 95, random);
                tries++;
                if (finds.Count == 0) { empty++; continue; }
                Assert.Single(finds);
                // A barrel's special item is getSpecialItemForThisMineLevel's, by the floor and the tile.
                if (!allowed.Contains(finds[0].ItemId))
                    Assert.Equal(GameStateEndpoints.SpecialMineItem(floor, x, y, 9), finds[0].ItemId);
                Assert.InRange(finds[0].Amount, 1, 5);
            }
        }
        // A fifth are empty, and the 0.65 / 0.8 and 0.4 branches leave some more with nothing.
        Assert.InRange(empty / (double)tries, 0.25, 0.5);
        // The same barrel on the same day always holds the same (Random(x + y * 10000 + daysPlayed)).
        Assert.Equal(GameStateEndpoints.BarrelContents(12, 7, 3, 4, true, new Random(1)),
            GameStateEndpoints.BarrelContents(12, 7, 3, 4, true, new Random(2)));
        Assert.Contains(GameStateEndpoints.SpecialMineItem(15, 3, 4, 2),
            new[] { "weapon_16", "weapon_24", "boot_504", "boot_505", "ring_516", "ring_518" });
    }

    [Fact]
    public void BuriedMineItemsFollowCheckForBuriedItem()
    {
        var random = new Random(11);
        int found = 0;
        for (int i = 0; i < 4000; i++)
        {
            var finds = GameStateEndpoints.BuriedMineItem(45, true, 3, random);
            if (finds.Count == 0) continue;
            found++;
            // Frozen floors: their artifacts 122 / 336 and geode 536, never the other areas' 121 / 97 / 535.
            Assert.DoesNotContain(finds[0].ItemId, new[] { "object_121", "object_97", "object_535", "object_537" });
        }
        // 15% of the hoed tiles hold something, less the 8% of the commonest branch that only throws dirt.
        Assert.InRange(found / 4000.0, 0.10, 0.17);
        // The quarry hides nothing.
        Assert.All(Enumerable.Range(0, 200), _ => Assert.Empty(GameStateEndpoints.BuriedMineItem(77377, true, 3, random)));
        // A lost book only once the first was found (the "lostBookFound" mail), else Mixed Seeds.
        Assert.DoesNotContain(Enumerable.Range(0, 20000).Select(_ => GameStateEndpoints.BuriedMineItem(5, false, 0, random))
            .SelectMany(f => f), f => f.ItemId == "object_102");
    }

    [Fact]
    public void MineFloorItemsByArea()
    {
        Assert.Contains("object_86", GameStateEndpoints.MineFloorItems(12));
        Assert.DoesNotContain("object_420", GameStateEndpoints.MineFloorItems(12));
        Assert.Contains("object_84", GameStateEndpoints.MineFloorItems(45));
        Assert.DoesNotContain("object_420", GameStateEndpoints.MineFloorItems(45));
        Assert.Contains("object_422", GameStateEndpoints.MineFloorItems(85));
        Assert.Contains("object_82", GameStateEndpoints.MineFloorItems(85));
        Assert.Empty(GameStateEndpoints.MineFloorItems(1));
    }

    [Fact]
    public async Task MineBarrelsDigsAndFloorItemsAreClaimedOncePerTileAndVisit()
    {
        using var world = await Start("mineobjects");
        await world.Edit(state => { state.GameDay = 6; state.DeepestMineFloor = 85; state.BagSize = 36; });
        await world.StandAt("12", 10, 10);
        Task<HttpResponseMessage> Post(string kind, int floor, int x, int y, string? item = null) =>
            world.Client.PostAsJsonAsync("/api/game/mine/" + kind,
                new MineForageRequest(Guid.NewGuid(), floor, 31, x, y, item));

        // A barrel: what it held is in the bag; the same barrel of the visit breaks once.
        using (var barrel = await Post("barrel", 12, 10, 10))
        {
            Assert.Equal(HttpStatusCode.OK, barrel.StatusCode);
            var snapshot = (await barrel.Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.NotNull(snapshot.MineFinds);
            foreach (var find in snapshot.MineFinds!)
                Assert.Contains(snapshot.Inventory, stack => stack.ItemId == find.ItemId);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("barrel", 12, 10, 10)).StatusCode);
        // Out of reach, or on a floor that has none (every tenth).
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("barrel", 12, 40, 40)).StatusCode);
        await world.StandAt("10", 10, 10);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("barrel", 10, 10, 10)).StatusCode);

        // Hoeing: once per tile and visit; not in the quarry.
        await world.StandAt("12", 10, 10);
        Assert.Equal(HttpStatusCode.OK, (await Post("dig", 12, 11, 10)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("dig", 12, 11, 10)).StatusCode);
        await world.StandAt("77377", 10, 10);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("dig", 77377, 10, 10)).StatusCode);

        // Floor items: only what the floor can hold; a mushroom is forage (7 Foraging experience).
        await world.StandAt("12", 10, 10);
        using (var quartz = await Post("forage", 12, 10, 11, "object_86"))
        {
            Assert.Equal(HttpStatusCode.OK, quartz.StatusCode);
            var snapshot = (await quartz.Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.Contains(snapshot.Inventory, stack => stack.ItemId == snapshot.MineFinds![0].ItemId);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("forage", 12, 10, 11, "object_86")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("forage", 12, 9, 10, "object_84")).StatusCode);
        await world.StandAt("85", 10, 10);
        int foraging = (await world.Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!.SkillExperience[2];
        using (var mushroom = await Post("forage", 85, 10, 10, "object_420"))
        {
            Assert.True(mushroom.IsSuccessStatusCode, await mushroom.Content.ReadAsStringAsync());
            var snapshot = (await mushroom.Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.Equal(foraging + 7 * snapshot.MineFinds![0].Amount, snapshot.SkillExperience[2]);
        }
    }

    [Fact]
    public async Task PlatformBarrelsStayBrokenAcrossVisits()
    {
        using var world = await Start("mineplatforms");
        await world.Edit(state => { state.GameDay = 6; state.DeepestMineFloor = 12; state.BagSize = 36; });
        await world.StandAt("12", 10, 10);
        async Task<int?> Left()
        {
            var state = (await world.Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
            return state.MinePlatformBarrels.FirstOrDefault(entry => entry.Floor == 12)?.Left;
        }
        // permanentMineChanges: the first visit counts the platform barrels; a later count changes nothing.
        Assert.Null(await Left());
        Assert.Equal(HttpStatusCode.OK, (await world.Client.PostAsJsonAsync("/api/game/mine/platforms",
            new MinePlatformsRequest(Guid.NewGuid(), 12, 3))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await world.Client.PostAsJsonAsync("/api/game/mine/platforms",
            new MinePlatformsRequest(Guid.NewGuid(), 12, 5))).StatusCode);
        Assert.Equal(3, await Left());
        // A platform barrel broken does not come back (updateMineLevelData(0, -1)); an edge barrel is not counted.
        Assert.Equal(HttpStatusCode.OK, (await world.Client.PostAsJsonAsync("/api/game/mine/barrel",
            new MineObjectRequest(Guid.NewGuid(), 12, 40, 10, 10, true))).StatusCode);
        Assert.Equal(2, await Left());
        Assert.Equal(HttpStatusCode.OK, (await world.Client.PostAsJsonAsync("/api/game/mine/barrel",
            new MineObjectRequest(Guid.NewGuid(), 12, 40, 11, 10))).StatusCode);
        Assert.Equal(2, await Left());
        // Another floor, or a count beyond what a floor can hold, is refused.
        Assert.Equal(HttpStatusCode.BadRequest, (await world.Client.PostAsJsonAsync("/api/game/mine/platforms",
            new MinePlatformsRequest(Guid.NewGuid(), 13, 2))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await world.Client.PostAsJsonAsync("/api/game/mine/platforms",
            new MinePlatformsRequest(Guid.NewGuid(), 12, 500))).StatusCode);
    }
}
