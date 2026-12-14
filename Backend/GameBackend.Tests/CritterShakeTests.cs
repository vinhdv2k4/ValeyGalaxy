using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Seeds and berries that ambient critters shake loose (CritterShakes.cs, "critter_forage").</summary>
[Collection("Database")]
public sealed class CritterShakeTests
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

        public async Task<HttpResponseMessage> ShakeTree(string location, int x, int y, int type) =>
            await Client.PostAsJsonAsync("/api/game/critters/tree-shake",
                new CritterTreeShakeRequest(Guid.NewGuid(), location, x, y, type));

        public async Task<GameSnapshot> State() => (await Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
    }

    private static async Task<World> Start(string name)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-critters-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "critters.db"),
            "CritterShakeTestsSecret_2026_LongEnoughToSign");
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

    private static List<int> SeededColumns(Guid user, int day, string location, int y, bool seeded) =>
        Enumerable.Range(0, 512).Where(x => GameStateEndpoints.TreeHasSeed(user, day, $"{location}:{x}:{y}") == seeded).ToList();

    [Fact]
    public async Task SquirrelShakesTheTreesSeedOntoTheGroundOncePerDay()
    {
        using var world = await Start("squirrelwatch");
        await world.Edit((state, _) => state.GameDay = 70); // fall 14: maple trees give hazelnuts
        var seeded = SeededColumns(world.UserId, 70, "Forest", 20, true);
        var bare = SeededColumns(world.UserId, 70, "Forest", 20, false);
        Assert.True(seeded.Count >= 3);
        // About 5% of grown trees have a seed on a given day (Tree.dayUpdate).
        Assert.InRange(seeded.Count, 5, 60);

        int maple = seeded[0], oak = seeded[1], stump = seeded[2], empty = bare[0];
        await world.StandAt("Forest", maple, 25);
        var shook = await world.ShakeTree("Forest", maple, 20, 2);
        Assert.True(shook.IsSuccessStatusCode, await shook.Content.ReadAsStringAsync());
        var drop = Assert.Single((await world.State()).FruitTreeDrops);
        Assert.Equal(new FruitTreeDrop("Forest", maple, 20, "object_408", 1), drop);

        // hasSeed is gone once shaken: another squirrel the same day drops nothing.
        (await world.ShakeTree("Forest", maple, 20, 2)).EnsureSuccessStatusCode();
        Assert.Equal(1, Assert.Single((await world.State()).FruitTreeDrops).Amount);

        await world.StandAt("Forest", oak, 25);
        (await world.ShakeTree("Forest", oak, 20, 1)).EnsureSuccessStatusCode();
        Assert.Contains((await world.State()).FruitTreeDrops, d => d.X == oak && d.ItemId == "object_309");

        // A tree without a seed today, and a stump, drop nothing.
        await world.StandAt("Forest", empty, 25);
        (await world.ShakeTree("Forest", empty, 20, 3)).EnsureSuccessStatusCode();
        await world.Edit((_, progress) => progress.NaturalResources[$"Forest:{stump}:20"] =
            new NaturalResourceState("Forest", stump, 20, "tree", true, 0, 0));
        await world.StandAt("Forest", stump, 25);
        (await world.ShakeTree("Forest", stump, 20, 3)).EnsureSuccessStatusCode();
        Assert.Equal(2, (await world.State()).FruitTreeDrops.Length);

        // Nobody near to see the squirrel: refused.
        await world.StandAt("Forest", maple, 60);
        Assert.False((await world.ShakeTree("Forest", seeded[3 % seeded.Count], 20, 3)).IsSuccessStatusCode);

        // Before fall 14 a maple gives its own seed.
        await world.Edit((state, progress) => { state.GameDay = 60; progress.FruitTreeDrops.Clear(); });
        int spring = SeededColumns(world.UserId, 60, "Forest", 20, true)[0];
        await world.StandAt("Forest", spring, 25);
        (await world.ShakeTree("Forest", spring, 20, 2)).EnsureSuccessStatusCode();
        Assert.Equal("object_310", Assert.Single((await world.State()).FruitTreeDrops).ItemId);
    }

    [Fact]
    public async Task RabbitShakesBerriesOntoTheGroundSharingTheBushesDailyHarvest()
    {
        using var world = await Start("rabbitwatch");
        await world.Edit((state, _) => state.GameDay = 64); // fall 8: blackberry season
        await world.StandAt("Forest", 40, 40); // ten tiles off: the rabbit is on screen
        var rabbit = await world.Client.PostAsJsonAsync("/api/game/events/action", new DailyEventRequest(
            Guid.NewGuid(), "blackberry_season", "critter_forage", 64, "Forest", X: 40, Y: 30));
        Assert.True(rabbit.IsSuccessStatusCode, await rabbit.Content.ReadAsStringAsync());
        var state = (await rabbit.Content.ReadFromJsonAsync<GameSnapshot>())!;
        Assert.DoesNotContain(state.Inventory, stack => stack.ItemId == "object_410");
        Assert.Equal(new FruitTreeDrop("Forest", 40, 30, "object_410", 1), Assert.Single(state.FruitTreeDrops));

        // The bush is bare for the rest of the day: neither a rabbit nor the farmer gets more.
        await world.StandAt("Forest", 40, 30);
        (await world.Client.PostAsJsonAsync("/api/game/events/action", new DailyEventRequest(
            Guid.NewGuid(), "blackberry_season", "forage", 64, "Forest", X: 40, Y: 30))).EnsureSuccessStatusCode();
        state = await world.State();
        Assert.DoesNotContain(state.Inventory, stack => stack.ItemId == "object_410");
        Assert.Equal(1, Assert.Single(state.FruitTreeDrops).Amount);

        // The berries are picked up like any dropped item.
        var pickup = await world.Client.PostAsJsonAsync("/api/game/fruit-trees/pickup",
            new FruitTreeRequest(Guid.NewGuid(), "Forest", 40, 30));
        Assert.True(pickup.IsSuccessStatusCode, await pickup.Content.ReadAsStringAsync());
        state = await world.State();
        Assert.Contains(state.Inventory, stack => stack.ItemId == "object_410");
        Assert.Empty(state.FruitTreeDrops);

        // Out of season nothing falls.
        await world.Edit((s, _) => s.GameDay = 70);
        await world.StandAt("Forest", 40, 40);
        Assert.False((await world.Client.PostAsJsonAsync("/api/game/events/action", new DailyEventRequest(
            Guid.NewGuid(), "blackberry_season", "critter_forage", 70, "Forest", X: 41, Y: 30))).IsSuccessStatusCode);
    }
}
