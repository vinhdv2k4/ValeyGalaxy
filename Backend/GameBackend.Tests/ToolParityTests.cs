using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Parity audit module 2 (Hoe.cs, WateringCan.cs, Axe.cs, Pickaxe.cs, MeleeWeapon scythe, Farmer stamina).</summary>
[Collection("Database")]
public sealed class ToolParityTests
{
    private const string TestSecret = "ToolParityTestsSecret_2026_MustBeLongEnough!!";

    [Fact]
    public void TillingFindsClayThreePercentOfTheTime()
    {
        var user = Guid.NewGuid();
        int found = 0, rolls = 0;
        for (int x = 0; x < 80; x++)
            for (int y = 0; y < 60; y++, rolls++)
                if (GameStateEndpoints.HoeFindsClay(user, 3, x, y, rolls)) found++;
        Assert.InRange(found / (double)rolls, 0.02, 0.04);
        // The same tile, day and count of hoed dirt always gives the same answer.
        Assert.Equal(GameStateEndpoints.HoeFindsClay(user, 3, 10, 10, 5), GameStateEndpoints.HoeFindsClay(user, 3, 10, 10, 5));
    }

    [Fact]
    public void OnlyAScytheCutsHay()
    {
        Assert.Equal(0.5, GameStateEndpoints.HayChance("weapon_47"));
        Assert.Equal(0.5, GameStateEndpoints.HayChance("scythe"));
        Assert.Equal(0.75, GameStateEndpoints.HayChance("weapon_53"));
        Assert.Null(GameStateEndpoints.HayChance("weapon_0"));
        Assert.Null(GameStateEndpoints.HayChance("hoe"));
        Assert.Null(GameStateEndpoints.HayChance(null));
        var user = Guid.NewGuid();
        int half = 0, golden = 0, n = 0;
        for (int x = 0; x < 60; x++)
            for (int y = 0; y < 60; y++, n++)
            {
                if (GameStateEndpoints.HayRoll(user, 5, x, y, 0.5)) half++;
                if (GameStateEndpoints.HayRoll(user, 5, x, y, 0.75)) golden++;
            }
        Assert.InRange(half / (double)n, 0.45, 0.55);
        Assert.InRange(golden / (double)n, 0.70, 0.80);
    }

    [Fact]
    public void ArtifactSpotsFollowDigUpArtifactSpot()
    {
        var user = Guid.NewGuid();
        const int spring = 3, winter = 3 * 28 + 3;
        var farm = new List<(string, int, string?)>();
        var town = new List<(string, int, string?)>();
        var allBooks = new List<(string, int, string?)>();
        var winterTown = new List<(string, int, string?)>();
        var winterDesert = new List<(string, int, string?)>();
        var springBeach = new List<(string, int, string?)>();
        for (int x = 0; x < 50; x++)
            for (int y = 0; y < 40; y++)
            {
                farm.Add(GameStateEndpoints.ArtifactSpotFind(user, spring, "Farm", x, y, 0));
                town.Add(GameStateEndpoints.ArtifactSpotFind(user, spring, "Town", x, y, 0));
                allBooks.Add(GameStateEndpoints.ArtifactSpotFind(user, spring, "Town", x, y, 21));
                winterTown.Add(GameStateEndpoints.ArtifactSpotFind(user, winter, "Town", x, y, 0));
                winterDesert.Add(GameStateEndpoints.ArtifactSpotFind(user, winter, "Desert", x, y, 0));
                springBeach.Add(GameStateEndpoints.ArtifactSpotFind(user, spring, "Beach", x, y, 0));
            }
        // No lost books on the farm; in town one spot in five gives one, and the map's own list one more in five of what is left.
        Assert.DoesNotContain(farm, find => find.Item1 == "object_102");
        Assert.InRange(town.Count(find => find.Item1 == "object_102") / (double)town.Count, 0.24, 0.36);
        // Once all 21 are found, Mixed Seeds (770) instead.
        Assert.DoesNotContain(allBooks, find => find.Item1 == "object_102");
        // Spring: Rice Shoots (273) 2 to 5, but not on the beach or in the desert.
        Assert.Contains(town, find => find.Item1 == "object_273");
        Assert.All(town.Where(find => find.Item1 == "object_273"), find => Assert.InRange(find.Item2, 2, 5));
        Assert.DoesNotContain(springBeach, find => find.Item1 == "object_273");
        // Winter: Winter Root (412) or Snow Yam (416) half the time, never in the desert.
        double roots = winterTown.Count(find => find.Item1 is "object_412" or "object_416") / (double)winterTown.Count;
        Assert.InRange(roots, 0.2, 0.5);
        Assert.Contains(winterTown, find => find.Item1 == "object_416");
        Assert.DoesNotContain(winterDesert, find => find.Item1 is "object_412" or "object_416");
        Assert.DoesNotContain(winterTown, find => find.Item1 == "object_273");
        // The rest of the ground (Data/Locations): one to three.
        Assert.All(town.Concat(winterTown).Concat(farm).Where(find => find.Item1 is "object_330" or "object_770"),
            find => Assert.InRange(find.Item2, 1, 3));
        // A Warp Totem (688-690) only comes up with clay, and not in the first month.
        Assert.All(town, find => Assert.Null(find.Item3));
        var summer = new List<(string, int, string?)>();
        for (int x = 0; x < 50; x++)
            for (int y = 0; y < 40; y++)
                summer.Add(GameStateEndpoints.ArtifactSpotFind(user, 28 + 5, "Town", x, y, 0));
        var totems = summer.Where(find => find.Item3 != null).ToList();
        Assert.NotEmpty(totems);
        Assert.All(totems, find => Assert.Equal("object_330", find.Item1));
        Assert.All(totems, find => Assert.Contains(find.Item3, new[] { "object_688", "object_689", "object_690" }));
        double share = totems.Count / (double)summer.Count(find => find.Item1 == "object_330");
        Assert.InRange(share, 0.05, 0.15);
    }

    [Fact]
    public Task TillingDropsClayWhereTheRollSays() => Run("clay", async (factory, client, userId) =>
    {
        int day = (await State(client)).GameDay;
        // Count the dirt already hoed so that the next tile is a find.
        int hoed = Enumerable.Range(0, 5000).First(n => GameStateEndpoints.HoeFindsClay(userId, day, 6, 5, n));
        await Edit(factory, userId, (_, progress) => progress.DirtHoed = hoed);
        var tilled = await client.PostAsJsonAsync("/api/game/farm/soil", new FarmSoilRequest(Guid.NewGuid(), 6, 5, false));
        Assert.True(tilled.IsSuccessStatusCode, await tilled.Content.ReadAsStringAsync());
        var state = await State(client);
        // On the ground just below the soil row, for the farmer to pick up.
        Assert.Contains(state.FruitTreeDrops!, drop => drop is { Location: "Farm", X: 6, Y: 6, ItemId: "object_330", Amount: 1 });
        Assert.Equal(hoed + 1, Progress(factory, userId).DirtHoed);

        bool next = GameStateEndpoints.HoeFindsClay(userId, day, 7, 5, hoed + 1);
        (await client.PostAsJsonAsync("/api/game/farm/soil", new FarmSoilRequest(Guid.NewGuid(), 7, 5, false))).EnsureSuccessStatusCode();
        state = await State(client);
        Assert.Equal(next, state.FruitTreeDrops!.Any(drop => drop.X == 7 && drop.Y == 6));
        Assert.Equal(hoed + 2, Progress(factory, userId).DirtHoed);
    });

    [Fact]
    public Task HayComesOnlyFromAScytheInTheBagAndAnywhere() => Run("hay", async (factory, client, userId) =>
    {
        int day = (await State(client)).GameDay;
        await client.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(30.5f, -30.5f, 0, 1, "Town"));
        var lucky = new Queue<(int X, int Y)>(
            from x in Enumerable.Range(28, 5) from y in Enumerable.Range(28, 5)
            where GameStateEndpoints.HayRoll(userId, day, x, y, 0.5) select (x, y));
        Assert.True(lucky.Count >= 4);
        async Task<int> Cut(string tool)
        {
            var (x, y) = lucky.Dequeue();
            var cut = await client.PostAsJsonAsync("/api/game/resources/clear",
                new NaturalResourceRequest(Guid.NewGuid(), "Town", x, y, "grass", false, tool));
            Assert.True(cut.IsSuccessStatusCode, await cut.Content.ReadAsStringAsync());
            return (await cut.Content.ReadFromJsonAsync<GameSnapshot>())!.PiecesOfHay;
        }

        // No silo: no room for hay.
        await Edit(factory, userId, (state, _) => Give(state, "weapon_47"));
        Assert.Equal(0, await Cut("weapon_47"));
        await Edit(factory, userId, (_, progress) =>
            progress.RanchHomes.Add(new RanchBuilding(Guid.NewGuid(), "Silo", 30, 40, 1, 1, 1)));
        // A sword cuts grass without hay; a scythe it does not carry gives none either.
        Assert.Equal(0, await Cut("weapon_0"));
        Assert.Equal(0, await Cut("weapon_53"));
        // The scythe in the bag, off the farm: hay in the farm's silo.
        Assert.Equal(1, await Cut("weapon_47"));
    });

    [Fact]
    public Task AnExhaustedFarmerSavesNegativeEnergy() => Run("stamina", async (_, client, _) =>
    {
        int day = (await State(client)).GameDay;
        PlayerSession Session(int stamina) => new(day, "Farm", 6.5f, -5.5f, 0, -1, 900, stamina, 100);
        // Farmer.Stamina is clamped to -16; the farmer passes out at -15.
        Assert.True((await client.PostAsJsonAsync("/api/game/session", Session(-16))).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/game/session", Session(-17))).StatusCode);
        Assert.Equal(-16, (await State(client)).Session!.Stamina);
    });

    private static async Task<GameSnapshot> State(HttpClient client) =>
        (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;

    private static PlayerProgress Progress(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, Guid userId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDb>();
        return PlayerProgress.FromJson(db.PlayerStates.AsNoTracking().Single(s => s.UserId == userId).ProgressJson);
    }

    private static async Task Edit(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, Guid userId,
        Action<PlayerState, PlayerProgress> change)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDb>();
        var state = await db.PlayerStates.SingleAsync(s => s.UserId == userId);
        var progress = PlayerProgress.FromJson(state.ProgressJson);
        change(state, progress);
        state.ProgressJson = JsonSerializer.Serialize(progress);
        state.Version++;
        await db.SaveChangesAsync();
    }

    /// <summary>Puts the item in the bag's last slot (the starter bag can be full).</summary>
    private static void Give(PlayerState state, string itemId)
    {
        var inventory = JsonSerializer.Deserialize<List<StackEntry>>(state.InventoryJson)!;
        int slot = state.BagSize - 1;
        inventory.RemoveAll(s => s.Slot == slot);
        inventory.Add(new StackEntry { Slot = slot, ItemId = itemId, Amount = 1 });
        state.InventoryJson = JsonSerializer.Serialize(inventory);
    }

    private static async Task Run(string name, Func<Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>, HttpClient, Guid, Task> body)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-tool-" + name + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "tool.db"), TestSecret);
            using var client = factory.CreateClient();
            string user = "tool_" + Guid.NewGuid().ToString("N")[..8];
            var registration = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest(user, user + "@example.com", "Password123!", "Password123!"));
            registration.EnsureSuccessStatusCode();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await registration.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            await State(client);
            Guid userId;
            using (var scope = factory.Services.CreateScope())
                userId = await scope.ServiceProvider.GetRequiredService<GameDb>().Users
                    .Where(u => u.Username == user).Select(u => u.Id).SingleAsync();
            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(6.5f, -5.5f, 0, -1, "Farm"))).EnsureSuccessStatusCode();
            await body(factory, client, userId);
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { }
        }
    }
}
