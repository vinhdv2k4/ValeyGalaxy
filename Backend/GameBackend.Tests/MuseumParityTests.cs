using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Parity audit module 21 (LibraryMuseum.cs, MuseumMenu.cs, artifact spots, first finds, achievements).</summary>
[Collection("Database")]
public sealed class MuseumParityTests
{
    private const string Museum = GameStateEndpoints.MuseumLocation;

    [Fact]
    public Task APieceGoesOnTheChosenFreeTable() => Run("place", async (factory, client, userId) =>
    {
        await Edit(factory, userId, (state, _) => state.InventoryJson = Bag(("object_96", 1), ("object_97", 1), ("object_98", 1)));
        await Stand(client, Museum, 3.5f, -9.5f);
        async Task<HttpResponseMessage> Donate(int slot, string id, int? x, int? y) =>
            await client.PostAsJsonAsync("/api/game/museum/donate", new MuseumDonateRequest(Guid.NewGuid(), slot, id, x, y));
        var first = await Ok(await Donate(0, "object_96", 48, 7));
        Assert.Contains(new MuseumPlacement(96, 48, 7), first.MuseumPlacements);
        // Not a table, or taken: the piece stays in the bag.
        Assert.Equal(HttpStatusCode.BadRequest, (await Donate(1, "object_97", 3, 9)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Donate(1, "object_97", 48, 7)).StatusCode);
        Assert.Contains((await State(client)).Inventory, stack => stack.ItemId == "object_97");
        // The same request twice gives one piece only.
        var request = new MuseumDonateRequest(Guid.NewGuid(), 1, "object_97", 26, 5);
        await Ok(await client.PostAsJsonAsync("/api/game/museum/donate", request));
        var twice = await Ok(await client.PostAsJsonAsync("/api/game/museum/donate", request));
        Assert.Equal(new[] { 96, 97 }, twice.MuseumDonations);
        // Two pieces for one table at once: one of them is refused.
        var race = await Task.WhenAll(Donate(2, "object_98", 30, 5), Donate(2, "object_98", 31, 5));
        Assert.Single(race, answer => answer.IsSuccessStatusCode);
        Assert.Equal(3, (await State(client)).MuseumDonations.Length);
    });

    [Fact]
    public Task ThePieceOnTheCursorIsGivenAndNotesAreReadInTheMuseum() => Run("cursor", async (factory, client, userId) =>
    {
        await Edit(factory, userId, (state, progress) =>
        {
            state.InventoryJson = Bag(("object_96", 1));
            progress.HeldItem = new StackEntry { Slot = -1, ItemId = "object_97", Amount = 2 };
            progress.LostBooksFound = 2;
        });
        await Stand(client, Museum, 3.5f, -9.5f);
        Task<HttpResponseMessage> Give(string item, int x) => client.PostAsJsonAsync("/api/game/museum/donate",
            new MuseumDonateRequest(Guid.NewGuid(), -1, item, x, 5));
        Assert.Equal(HttpStatusCode.BadRequest, (await Give("object_96", 26)).StatusCode);
        var given = await Ok(await Give("object_97", 26));
        Assert.Equal(1, given.Crafting?.Held?.Amount);
        Assert.Single(given.Inventory, stack => stack.ItemId == "object_96");
        Assert.Equal(HttpStatusCode.BadRequest, (await Give("object_97", 29)).StatusCode);

        int day = given.GameDay;
        async Task<HttpResponseMessage> Read(string id) => await client.PostAsJsonAsync("/api/game/milestones",
            new MilestoneRequest(Guid.NewGuid(), "complete", id, day, 900, Museum));
        // GameLocation.readNote: note N needs N books, the first none.
        Assert.Contains("lb_2", (await Ok(await Read("lb_2"))).Milestones.Seen);
        Assert.Contains("lb_0", (await Ok(await Read("lb_0"))).Milestones.Seen);
        foreach (string wrong in new[] { "lb_3", "lb_-1", "lb_x", "lb_21" })
            Assert.Equal(HttpStatusCode.BadRequest, (await Read(wrong)).StatusCode);
        await Stand(client, "Farm", 64.5f, -15.5f);
        Assert.Equal(HttpStatusCode.BadRequest, (await Read("lb_1")).StatusCode);
    });

    [Fact]
    public Task ARewardStaysOnTheCursorWithAFullBagAndTheStardropIsEaten() => Run("rewards", async (factory, client, userId) =>
    {
        int[] pieces = AllPieces();
        Assert.Equal(GameStateEndpoints.MuseumPieces, pieces.Length);
        await Edit(factory, userId, (state, progress) =>
        {
            state.InventoryJson = Bag(Enumerable.Range(0, 12).Select(i => ("weapon_" + i, 1)).ToArray());
            state.BagSize = 12;
            progress.MuseumDonations = pieces.ToList();
        });
        await Stand(client, Museum, 3.5f, -9.5f);
        async Task<HttpResponseMessage> Claim(string key) =>
            await client.PostAsJsonAsync("/api/game/museum/rewards", new MuseumClaimRequest(Guid.NewGuid(), key));
        Assert.Equal(30, (await State(client)).MuseumRewards.Length);
        var held = await Ok(await Claim("museum5"));
        Assert.Equal(9, held.Crafting?.Held?.Amount);
        // Another item has nowhere to go: it waits.
        Assert.Equal(HttpStatusCode.BadRequest, (await Claim("museum10")).StatusCode);
        Assert.Contains("museum10", (await State(client)).MuseumRewardsPending);
        // The Stardrop is eaten, the guide read and the recipe learned with no room at all.
        var eaten = await Ok(await Claim("museumComplete"));
        Assert.Equal(1, eaten.StardropsEaten);
        Assert.Contains("canUnderstandDwarves", (await Ok(await Claim("dwarf"))).Milestones.Seen);
        Assert.Contains("Ancient Seeds", (await Ok(await Claim("ancient_seed_recipe"))).LearnedShopRecipes);
        // Stats.checkForArchaeologyAchievements: 40 and 95 pieces.
        Assert.Contains(5, eaten.Achievements);
        Assert.Contains(28, eaten.Achievements);
    });

    [Fact]
    public Task SixtyPiecesBringGuntherWithTheRustyKey() => Run("key", async (factory, client, userId) =>
    {
        int[] pieces = AllPieces();
        await Edit(factory, userId, (state, progress) =>
        {
            state.InventoryJson = Bag(("object_" + pieces[59], 1));
            progress.MuseumDonations = pieces.Take(59).ToList();
        });
        int day = (await State(client)).GameDay;
        async Task<HttpResponseMessage> Visit(int time)
        {
            await Stand(client, "Farm", 64.5f, -15.5f);
            return await client.PostAsJsonAsync("/api/game/milestones", new MilestoneRequest(Guid.NewGuid(), "complete",
                GameStateEndpoints.RustyKeyVisit, day, time, "Farm"));
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Visit(700)).StatusCode);
        await Stand(client, Museum, 3.5f, -9.5f);
        var sixty = await Ok(await client.PostAsJsonAsync("/api/game/museum/donate",
            new MuseumDonateRequest(Guid.NewGuid(), 0, "object_" + pieces[59])));
        Assert.DoesNotContain(sixty.MuseumRewardsPending, key => key == "museum60");
        Assert.DoesNotContain("rustyKey", sixty.Milestones.Seen);
        // Only in the morning, on the farm.
        Assert.Equal(HttpStatusCode.BadRequest, (await Visit(1400)).StatusCode);
        Assert.Contains("rustyKey", (await Ok(await Visit(700))).Milestones.Seen);
    });

    [Fact]
    public Task TheFirstFindBeginsTheMuseumQuest() => Run("quest", async (factory, client, userId) =>
    {
        // Before anything was found Gunther has no quest to give.
        await Stand(client, Museum, 3.5f, -9.5f);
        int day = (await State(client)).GameDay;
        async Task<HttpResponseMessage> Meet() => await client.PostAsJsonAsync("/api/game/milestones",
            new MilestoneRequest(Guid.NewGuid(), "complete", "museum_quest", day, 900, Museum));
        Assert.Equal(HttpStatusCode.BadRequest, (await Meet()).StatusCode);

        await Edit(factory, userId, (state, progress) =>
        {
            state.InventoryJson = Bag(("object_100", 1));
            progress.ArtifactSpots.Clear();
        });
        // Any change notices the piece in the bag (Farmer.foundArtifact).
        var found = await Ok(await client.PostAsJsonAsync("/api/game/quests/viewed", new QuestViewedRequest(Guid.NewGuid(), [])));
        Assert.Equal(new MuseumQuestStatus("quest23", day), found.MuseumQuest);
        Assert.Contains("artifactFound", found.Milestones.Seen);
        Assert.Equal("quest24", (await Ok(await Meet())).MuseumQuest?.Quest);
        long money = (await State(client)).Money;
        var donated = await Ok(await client.PostAsJsonAsync("/api/game/museum/donate", new MuseumDonateRequest(Guid.NewGuid(), 0, "object_100")));
        Assert.Contains(donated.Quests!.LetterRewards, reward => reward is { Id: "quest24", Gold: 250 });
        var paid = await Ok(await client.PostAsJsonAsync("/api/game/quests/claim", new QuestRequest(Guid.NewGuid(), "quest24")));
        Assert.Equal(money + 250, paid.Money);
        Assert.Null(paid.MuseumQuest);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/game/quests/claim",
            new QuestRequest(Guid.NewGuid(), "quest24"))).StatusCode);
    });

    [Fact]
    public Task AnOldSaveKeepsItsMuseum() => Run("old", async (factory, client, userId) =>
    {
        await Edit(factory, userId, (_, progress) =>
        {
            progress.MuseumDonations = AllPieces().Take(62).ToList();
            progress.MuseumRewardsClaimed = ["museum5", "museum60", "dwarf"];
            progress.Milestones.Seen.UnionWith(["rustyKey", "canUnderstandDwarves"]);
            progress.LostBooksFound = 4;
        });
        var state = await Ok(await client.PostAsJsonAsync("/api/game/quests/viewed", new QuestViewedRequest(Guid.NewGuid(), [])));
        Assert.Equal(62, state.MuseumPlacements.Length);
        Assert.DoesNotContain("museum5", state.MuseumRewardsPending);
        Assert.Contains("museum10", state.MuseumRewardsPending);
        // Neither a quest already behind the farmer nor a second visit with the key.
        Assert.Null(state.MuseumQuest);
        Assert.Contains("66", state.Milestones.Seen);
        Assert.Contains("lostBookFound", state.Milestones.Seen);
    });

    [Fact]
    public Task ASpotIsDugOnceUpCloseAndItsFindFallsOnTheGround() => Run("dig", async (factory, client, userId) =>
    {
        var state = await State(client);
        Assert.NotEmpty(state.ArtifactSpots);
        // Reading the state twice shows the same spots.
        Assert.Equal(state.ArtifactSpots, (await State(client)).ArtifactSpots);
        int day = state.GameDay;
        var tile = FreeTile("Town", state);
        // A spot whose find is known: no lost book.
        int x = tile.X, y = tile.Y;
        await Edit(factory, userId, (row, progress) =>
        {
            row.InventoryJson = Bag(("hoe", 1));
            progress.ArtifactSpots = [new ArtifactSpot("Town", x, y)];
            progress.ArtifactSpotsReady = true;
        });
        async Task<HttpResponseMessage> Hoe(int atX, int atY, int power = 0, string location = "Town") =>
            await client.PostAsJsonAsync("/api/game/ground/hoe",
                new GroundHoeRequest(Guid.NewGuid(), location, power, [new FarmTileRef(atX, atY)]));
        await Stand(client, "Town", x + 20.5f, 0.5f - y);
        Assert.Equal(HttpStatusCode.BadRequest, (await Hoe(x, y)).StatusCode);
        await Stand(client, "Town", x + 0.5f, 0.5f - y);
        // A basic hoe has no charge, and the farm has its own endpoint.
        Assert.Equal(HttpStatusCode.BadRequest, (await Hoe(x, y, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Hoe(x, y, 0, "Farm")).StatusCode);
        var expected = GameStateEndpoints.ArtifactSpotFind(userId, day, "Town", x, y, 0);
        var dug = await Ok(await Hoe(x, y));
        Assert.Empty(dug.ArtifactSpots);
        Assert.Contains($"{day}/Town/{x}/{y}", dug.GroundHoed);
        if (expected.ItemId == "object_102") Assert.Equal(1, dug.LostBooksFound);
        else Assert.Contains(dug.FruitTreeDrops, drop => drop.Location == "Town" && drop.X == x && drop.Y == y && drop.Amount == expected.Amount);
        // Once dug it is hoed ground: nothing more today.
        var again = await Ok(await Hoe(x, y));
        Assert.Equal(dug.FruitTreeDrops, again.FruitTreeDrops);
        Assert.Equal(dug.LostBooksFound, again.LostBooksFound);

        // Without a hoe there is no digging.
        await Edit(factory, userId, (row, _) => row.InventoryJson = "[]");
        Assert.Equal(HttpStatusCode.BadRequest, (await Hoe(x, y)).StatusCode);
    });

    [Fact]
    public Task TheFarmsSpotsAreDugWithTheSoil() => Run("farmspot", async (factory, client, userId) =>
    {
        int day = (await State(client)).GameDay;
        await Edit(factory, userId, (row, progress) =>
        {
            row.InventoryJson = Bag(("hoe", 1));
            progress.ArtifactSpots = [new ArtifactSpot("Farm", 6, 6)];
            progress.ArtifactSpotsReady = true;
        });
        await Stand(client, "Farm", 6.5f, -5.5f);
        var expected = GameStateEndpoints.ArtifactSpotFind(userId, day, "Farm", 6, 6, 0);
        var dug = await Ok(await client.PostAsJsonAsync("/api/game/farm/soil", new FarmSoilRequest(Guid.NewGuid(), 6, 5, false)));
        Assert.Empty(dug.ArtifactSpots);
        Assert.Contains(dug.FruitTreeDrops, drop => drop is { Location: "Farm", X: 6, Y: 6 } && drop.Amount == expected.Amount);
        // The tile is tilled too: hoeing it again changes nothing.
        var again = await Ok(await client.PostAsJsonAsync("/api/game/farm/soil", new FarmSoilRequest(Guid.NewGuid(), 6, 5, false)));
        Assert.Equal(dug.FruitTreeDrops, again.FruitTreeDrops);
    });

    [Fact]
    public Task SpotsStayOvernightAndFollowTheOriginalsNumbers() => Run("nights", async (factory, client, userId) =>
    {
        var state = await State(client);
        var maps = DailyEvents.ForageSpawns.ParseDigTiles(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "ContentData", "DigTiles.txt")));
        int kept = 0;
        var counts = new List<int>();
        for (int night = 0; night < 60; night++)
        {
            var before = state.ArtifactSpots;
            state = await Ok(await client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), state.GameDay + 1)));
            kept += state.ArtifactSpots.Intersect(before).Count();
            counts.Add(state.ArtifactSpots.Length);
            Assert.Equal(state.ArtifactSpots.Length, state.ArtifactSpots.Distinct().Count());
            Assert.All(state.ArtifactSpots, spot => Assert.True(maps[spot.Location].CanHoldSpot(spot.X, spot.Y, false)));
        }
        Assert.True(kept > 60, "spots stay until dug");
        Assert.True(counts.Average() is > 5 and < 40, counts.Average().ToString());
        Assert.Contains(state.ArtifactSpots, spot => spot.Location != "Farm");
    });

    [Fact]
    public void WinterGroundOffTheFarmHidesRoots()
    {
        var user = Guid.NewGuid();
        var finds = new List<string?>();
        for (int i = 0; i < 20000; i++) finds.Add(GameStateEndpoints.BuriedItem(user, 3 * 28 + 5, "Town", i % 130, i / 130, i));
        Assert.InRange(finds.Count(item => item is "object_412" or "object_416") / 20000.0, 0.06, 0.10);
        Assert.InRange(finds.Count(item => item == "object_330") / 20000.0, 0.018, 0.04);
        // Neither in the Desert nor in another season.
        for (int i = 0; i < 5000; i++)
        {
            Assert.False(GameStateEndpoints.BuriedItem(user, 3 * 28 + 5, "Desert", i % 50, i / 50, i) is "object_412" or "object_416");
            Assert.False(GameStateEndpoints.BuriedItem(user, 5, "Town", i % 50, i / 50, i) is "object_412" or "object_416");
        }
    }

    [Fact]
    public void AchievementsFollowStats()
    {
        var progress = new PlayerProgress();
        foreach (int fish in Enumerable.Range(128, 5).Concat(Enumerable.Range(136, 4))) GameProgression.RecordFish(progress, "fish_" + fish);
        // Rubbish and shells picked up are no species of fish.
        for (int i = 0; i < 120; i++) GameProgression.RecordFish(progress, "object_168");
        progress.FishCaught["object_152"] = 5;
        GameProgression.Evaluate(progress, 0);
        Assert.DoesNotContain(24, progress.Achievements);
        Assert.DoesNotContain(27, progress.Achievements);
        GameProgression.RecordFish(progress, "fish_140", 91);
        progress.HelpWantedCompleted = 10;
        GameProgression.Evaluate(progress, 0, 1);
        Assert.Subset(progress.Achievements, new HashSet<int> { 18, 24, 27, 29 });
        Assert.DoesNotContain(19, progress.Achievements);
        Assert.DoesNotContain(26, progress.Achievements);
        foreach (var (key, info) in GameObjectData.All)
            if (info.Type.Contains("Fish") && int.TryParse(key, out int index) && index is < 167 or (> 172 and < 898)) progress.FishCaught[key] = 1;
        progress.HelpWantedCompleted = 40;
        GameProgression.Evaluate(progress, 0, 2);
        Assert.Subset(progress.Achievements, new HashSet<int> { 19, 25, 26, 30 });
    }

    // ── Setup ────────────────────────────────────────────────────────────────────────────────

    private static int[] AllPieces() => GameObjectData.All
        .Where(pair => int.TryParse(pair.Key, out _) && (pair.Value.IsArtifact || pair.Value.Type.StartsWith("Minerals")))
        .Select(pair => int.Parse(pair.Key)).Order().ToArray();

    private static (int X, int Y) FreeTile(string location, GameSnapshot state)
    {
        var map = DailyEvents.ForageSpawns.ParseDigTiles(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "ContentData", "DigTiles.txt")))[location];
        var forage = DailyEvents.ForageSpawns.ForDay(DailyEvents.ForageSpawns.ParseTiles(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "ContentData", "ForageTiles.txt"))), location, state.GameDay)
            .Select(spot => (spot.X, spot.Y)).ToHashSet();
        return (from x in Enumerable.Range(0, map.Width) from y in Enumerable.Range(0, map.Height)
            where map.CanHoldSpot(x, y, false) && !forage.Contains((x, y)) select (x, y)).First();
    }

    private static string Bag(params (string Id, int Amount)[] stacks) => JsonSerializer.Serialize(
        stacks.Select((stack, slot) => new StackEntry { Slot = slot, ItemId = stack.Id, Amount = stack.Amount }));

    private static Task Stand(HttpClient client, string location, float x, float y) =>
        client.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(x, y, 0, 1, location))
            .ContinueWith(task => task.Result.EnsureSuccessStatusCode());

    private static async Task<GameSnapshot> State(HttpClient client) =>
        (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;

    private static async Task<GameSnapshot> Ok(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
    }

    private static async Task Edit(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, Guid userId,
        Action<PlayerState, PlayerProgress> change)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDb>();
        var state = await db.PlayerStates.SingleAsync(entry => entry.UserId == userId);
        var progress = PlayerProgress.FromJson(state.ProgressJson);
        change(state, progress);
        state.ProgressJson = JsonSerializer.Serialize(progress);
        await db.SaveChangesAsync();
    }

    private static async Task Run(string name, Func<Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>, HttpClient, Guid, Task> test)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-museum-" + name + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "game.db"), "MuseumParityTestsSecret_2026_LongEnough!");
            using var client = factory.CreateClient();
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("curator", "curator@example.com", "Password123!", "Password123!"));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            Guid userId;
            using (var scope = factory.Services.CreateScope())
                userId = scope.ServiceProvider.GetRequiredService<GameDb>().PlayerStates.Single().UserId;
            await test(factory, client, userId);
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { }
        }
    }
}
