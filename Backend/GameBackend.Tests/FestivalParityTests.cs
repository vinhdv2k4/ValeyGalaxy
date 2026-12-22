using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Festivals, night events and the story steps of ValleyStory.cs as the original has them.</summary>
[Collection("Database")]
public sealed class FestivalParityTests
{
    private static DailyEventRequest Act(string id, int day, string action, string location, int x = 0, int slot = -1, string? npc = null,
        int time = 1000, int[]? slots = null) => new(Guid.NewGuid(), id, action, day, location, time, false, npc, slot, x, 0, slots);

    private const string Events = "/api/game/events/action";

    [Fact]
    public async Task ADanceIsWorthAHeart()
    {
        await using var game = await Game.Start("dancer");
        await game.Save(progress => progress.FriendshipPoints["Leah"] = 1000, row => row.GameDay = 24);
        await game.Befriend("Leah", 1000);
        await game.Do(Events, Act("flower_dance", 24, "visit", "Forest"));
        await game.Do(Events, Act("flower_dance", 24, "activity", "Forest-FlowerFestival", npc: "Leah"));
        Assert.Equal(1250, (await game.Progress()).FriendshipPoints["Leah"]);
        // A second partner is not taken.
        await game.Do(Events, Act("flower_dance", 24, "activity", "Forest-FlowerFestival", npc: "Leah"));
        Assert.Equal(1250, (await game.Progress()).FriendshipPoints["Leah"]);
    }

    [Fact]
    public async Task TheTownJudgesTheSoupWhenTheGovernorTastesIt()
    {
        await using var game = await Game.Start("souper");
        await game.Save(progress => progress.FriendshipPoints["Leah"] = 500, row => row.GameDay = 39);
        await game.Befriend("Leah", 500);
        await game.Bag(new StackEntry { Slot = 0, ItemId = "object_24@2", Amount = 1 }, new StackEntry { Slot = 1, ItemId = "object_254@2", Amount = 1 });
        await game.Do(Events, Act("luau", 39, "visit", "Beach"));
        var state = await game.Do(Events, Act("luau", 39, "activity", "Beach-Luau", slot: 1)); // a gold Melon, 250g
        Assert.Equal(4, state.DailyEvents.LuauScore);
        Assert.Equal(500, (await game.Progress()).FriendshipPoints["Leah"]);
        await game.Do(Events, Act("luau", 39, "soup_taste", "Beach-Luau"));
        await game.Do(Events, Act("luau", 39, "soup_taste", "Beach-Luau"));
        Assert.Equal(620, (await game.Progress()).FriendshipPoints["Leah"]);
    }

    [Fact]
    public async Task ADearPoisonIsStillPoison()
    {
        await using var game = await Game.Start("poisoner");
        await game.Save(progress => progress.FriendshipPoints["Leah"] = 500, row => row.GameDay = 39);
        await game.Befriend("Leah", 500);
        await game.Bag(new StackEntry { Slot = 0, ItemId = "object_420@1", Amount = 1 }); // a silver Red Mushroom: 75g, -20
        await game.Do(Events, Act("luau", 39, "visit", "Beach"));
        var state = await game.Do(Events, Act("luau", 39, "activity", "Beach-Luau", slot: 0));
        Assert.Equal(0, state.DailyEvents.LuauScore);
        await game.Do(Events, Act("luau", 39, "soup_taste", "Beach-Luau"));
        Assert.Equal(460, (await game.Progress()).FriendshipPoints["Leah"]); // +60 for the price, -100 for the poison
    }

    [Fact]
    public async Task ThingsLeftOnTheStandWaitInTheLostAndFound()
    {
        await using var game = await Game.Start("stallholder");
        await game.Save(_ => { }, row => row.GameDay = 72);
        await game.Bag(new StackEntry { Slot = 0, ItemId = "object_24", Amount = 5 }, new StackEntry { Slot = 1, ItemId = "big_craftable_8", Amount = 1 });
        await game.Do(Events, Act("fair", 72, "visit", "Town"));
        Assert.False((await game.Post(Events, Act("fair", 72, "grange_add", "Town-Fair", -1, 0))).IsSuccessStatusCode); // too far away
        await game.Stand("Town-Fair", 38, 60);
        Assert.False((await game.Post(Events, Act("fair", 72, "grange_add", "Town-Fair", -1, 1))).IsSuccessStatusCode); // no Object
        Assert.False((await game.Post(Events, Act("fair", 72, "grange_prize", "Town-Fair"))).IsSuccessStatusCode);
        await game.Do(Events, Act("fair", 72, "grange_add", "Town-Fair", 4, 0));
        Assert.False((await game.Post(Events, Act("fair", 72, "grange_add", "Town-Fair", 4, 0))).IsSuccessStatusCode); // taken
        var state = await game.Do(Events, Act("fair", 72, "grange_add", "Town-Fair", -1, 0));
        Assert.Equal([4, 0], state.DailyEvents.GrangeDisplay.Select(stack => stack.Slot).ToArray());
        state = await game.Do(Events, Act("fair", 72, "grange_take", "Town-Fair", 0));
        Assert.Equal(4, Assert.Single(state.Inventory, stack => stack.ItemId == "object_24").Amount);
        state = await game.Do("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), 73));
        Assert.Empty(state.DailyEvents.GrangeDisplay);
        Assert.Equal("object_24", Assert.Single(state.Orders!.Returned).ItemId);
        Assert.True(state.Orders.NewReturned);
    }

    [Fact]
    public async Task FairFishingIsPaidForFirstAndGivesTwiceTheTokens()
    {
        await using var game = await Game.Start("fairfisher");
        await game.Save(_ => { }, row => { row.GameDay = 72; row.Money = 100; });
        await game.Do(Events, Act("fair", 72, "visit", "Town"));
        var state = await game.Do(Events, Act("fair", 72, "fishing_start", "Town-Fair"));
        Assert.Equal(50, state.Money);
        Assert.False((await game.Post(Events, Act("fair", 72, "fishing_game", "Town-Fair", 65))).IsSuccessStatusCode);
        state = await game.Do(Events, Act("fair", 72, "fishing_game", "Town-Fair", 44));
        Assert.Equal((44 + 5) / 10 * 6 * 2, state.DailyEvents.StarTokens);
        Assert.False((await game.Post(Events, Act("fair", 72, "fishing_game", "Town-Fair", 44))).IsSuccessStatusCode);
        await game.Do(Events, Act("fair", 72, "slingshot_start", "Town-Fair"));
        Assert.False((await game.Post(Events, Act("fair", 72, "fishing_start", "Town-Fair"))).IsSuccessStatusCode); // no money left
    }

    [Fact]
    public void TheWheelStopsOnBothColours()
    {
        var random = new Random(5);
        int green = 0, lucky = 0;
        for (int i = 0; i < 4000; i++)
        {
            if (GameStateEndpoints.SpinWheel(true, 0, random)) green++;
            if (GameStateEndpoints.SpinWheel(true, 10, random)) lucky++;
        }
        Assert.InRange(green, 1000, 3500);
        Assert.True(lucky > green);
    }

    [Fact]
    public void TheFairyStaysAwayFromRainAndWildSeeds()
    {
        FarmCropState wild = new() { TileX = 5, SeedItemId = "object_495" }, parsnip = new() { TileX = 6, SeedItemId = "object_472" };
        for (int seed = 0; seed < 20; seed++)
            Assert.Same(parsnip, GameStateEndpoints.FairyTarget([wild, parsnip], false, new Random(seed)));
        Assert.Null(GameStateEndpoints.FairyTarget([wild, parsnip], true, new Random(1)));
        Assert.Null(GameStateEndpoints.FairyTarget([wild], false, new Random(1)));
    }

    [Fact]
    public async Task TheEarthquakeComesInTheNightBeforeDayThirtyOne()
    {
        await using var game = await Game.Start("shaken");
        await game.Save(_ => { }, row => row.GameDay = 30);
        var state = await game.Do("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), 31));
        Assert.Equal("earthquake", state.FarmEvent?.Kind);
    }

    [Fact]
    public async Task VisitsTeachTheirRecipesOnce()
    {
        await using var game = await Game.Start("visited");
        await game.Save(progress =>
        {
            progress.FriendshipPoints["Gus"] = progress.FriendshipPoints["Linus"] = progress.FriendshipPoints["Caroline"] = 1300;
        }, row => row.GameDay = 10);
        Assert.DoesNotContain("Wild Bait", (await game.State()).Crafting!.Known);
        MilestoneRequest Scene(string id, string location, int time, int day = 10) => new(Guid.NewGuid(), "complete", id, day, time, location);
        await game.Stand("Mountain", 29, 9);
        Assert.False((await game.Post("/api/game/milestones", Scene("26", "Mountain", 1200))).IsSuccessStatusCode);
        var state = await game.Do("/api/game/milestones", Scene("26", "Mountain", 2030));
        Assert.Contains("Wild Bait", state.Crafting!.Known);
        await game.Stand("Farm", 64, 15);
        Assert.False((await game.Post("/api/game/milestones", Scene("900553", "Farm", 700))).IsSuccessStatusCode); // no greenhouse yet
        await game.Save(progress => progress.WeatherOverrides[10] = 0);
        await game.Do("/api/game/milestones", Scene("980558", "Farm", 700));
        state = await game.Do("/api/game/milestones", Scene("980558", "Farm", 700));
        Assert.Equal(1, Assert.Single(state.Inventory, stack => stack.ItemId == "big_craftable_209").Amount);
        await game.Stand("Sunroom", 5, 10);
        await game.Do("/api/game/milestones", Scene("caroline_tea", "Sunroom", 1200));
        state = await game.Do("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), 11));
        Assert.Contains("CarolineTea", state.Quests!.Letters);
        state = await game.Do("/api/game/quests/letter", new QuestRequest(Guid.NewGuid(), "CarolineTea"));
        Assert.Contains("Tea Sapling", state.Crafting!.Known);
    }

    [Fact]
    public async Task TheDarkTalismanOpensTheWayToTheWitch()
    {
        await using var game = await Game.Start("talisman");
        await game.Save(progress => { foreach (string room in new[] { "pantry", "crafts", "fish", "boiler", "vault", "bulletin" }) { progress.Milestones.Rooms.Add(room); progress.Milestones.RoomDays[room] = 1; } },
            row => row.GameDay = 40);
        await game.Bag(new StackEntry { Slot = 0, ItemId = "object_308", Amount = 1 });
        async Task<bool> Step(string step, string map, int x, int y, int slot = -1)
        {
            await game.Stand(map, x, y);
            return (await game.Post("/api/game/story-step", new StoryStepRequest(Guid.NewGuid(), step, slot))).IsSuccessStatusCode;
        }
        Assert.False(await Step("krobus", "Sewer", 31, 18));
        Assert.False(await Step("talisman", "BugLand", 31, 6));
        Assert.False(await Step("statue", "Railroad", 54, 36));
        await game.Do("/api/game/milestones", new MilestoneRequest(Guid.NewGuid(), "complete", "dark_talisman", 40, 1200, "Railroad"));
        Assert.Contains(28, (await game.State()).Quests!.Story.Select(quest => quest.Id));
        Assert.True(await Step("krobus", "Sewer", 31, 18));
        Assert.True(await Step("talisman", "BugLand", 31, 6));
        Assert.True(await Step("statue", "Railroad", 54, 36));
        Assert.True(await Step("goblin", "WitchSwamp", 20, 31));
        Assert.Contains(27, (await game.State()).Quests!.Story.Select(quest => quest.Id));
        Assert.True(await Step("goblin_gift", "WitchSwamp", 20, 31, 0));
        var state = await game.State();
        Assert.Empty(state.Inventory);
        Assert.DoesNotContain(state.Quests!.Story, quest => quest.Id is 27 or 28);
        Assert.Contains("henchmanGone", state.Milestones.Seen);
        // The Bouncer only steps aside for the club card.
        Assert.False(await Step("bouncer", "SandyHouse", 17, 4));
        await game.Save(progress => progress.Milestones.Seen.Add("hasClubCard"));
        Assert.True(await Step("bouncer", "SandyHouse", 17, 4));
    }

    [Fact]
    public async Task TheTrashBearWantsFourThings()
    {
        await using var game = await Game.Start("bearfriend");
        await game.Save(progress => progress.WeatherOverrides[226] = progress.WeatherOverrides[100] = 0, row => row.GameDay = 100);
        Assert.Equal("", (await game.State()).TrashBearWants); // from the third year on
        await game.Save(_ => { }, row => row.GameDay = 226);
        await game.Stand("Forest", 102, 97);
        for (int given = 0; given < 4; given++)
        {
            string wants = (await game.State()).TrashBearWants;
            Assert.NotEqual("", wants);
            await game.Bag(new StackEntry { Slot = 0, ItemId = "object_168", Amount = 1 }, new StackEntry { Slot = 1, ItemId = wants, Amount = 1 });
            Assert.False((await game.Post("/api/game/secrets/trash-bear", new SecretItemRequest(Guid.NewGuid(), 0))).IsSuccessStatusCode);
            var state = await game.Do("/api/game/secrets/trash-bear", new SecretItemRequest(Guid.NewGuid(), 1));
            Assert.Equal(given + 1, state.TrashBear);
        }
        Assert.Equal("", (await game.State()).TrashBearWants);
    }

    private sealed class Game : IAsyncDisposable
    {
        private readonly string directory = Path.Combine(Path.GetTempPath(), "doan-festival-parity-" + Guid.NewGuid().ToString("N"));
        private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory = null!;
        private HttpClient client = null!;

        internal static async Task<Game> Start(string name)
        {
            var game = new Game();
            Directory.CreateDirectory(game.directory);
            game.factory = DatabaseTestServer.Create(Path.Combine(game.directory, "festival.db"), "FestivalParitySecret_2026_LongEnough!");
            game.client = game.factory.CreateClient();
            using var register = await game.client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(name, name + "@example.com", "Password123!", "Password123!"));
            game.client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            await game.State();
            return game;
        }

        internal async Task<GameSnapshot> State() => (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
        internal Task<HttpResponseMessage> Post(string path, object body) => client.PostAsJsonAsync(path, body);
        internal async Task Stand(string location, int x, int y) =>
            (await Post("/api/world/presence/sync", new WorldPlayerSyncRequest(x + 0.5f, -y - 0.5f, 0, 1, location))).EnsureSuccessStatusCode();

        internal async Task<GameSnapshot> Do(string path, object body)
        {
            using var answer = await Post(path, body);
            Assert.True(answer.IsSuccessStatusCode, path + ": " + await answer.Content.ReadAsStringAsync());
            return (await answer.Content.ReadFromJsonAsync<GameSnapshot>())!;
        }

        internal async Task<PlayerProgress> Progress()
        {
            using var scope = factory.Services.CreateScope();
            return PlayerProgress.FromJson((await scope.ServiceProvider.GetRequiredService<GameDb>().PlayerStates.AsNoTracking().SingleAsync()).ProgressJson);
        }

        internal async Task Save(Action<PlayerProgress> change, Action<PlayerState>? row = null)
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            var state = await db.PlayerStates.SingleAsync();
            var progress = PlayerProgress.FromJson(state.ProgressJson);
            change(progress);
            state.ProgressJson = JsonSerializer.Serialize(progress);
            row?.Invoke(state);
            await db.SaveChangesAsync();
        }

        internal async Task Befriend(string npc, int points)
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            var state = await db.PlayerStates.SingleAsync();
            db.NpcFriendships.Add(new NpcFriendship { UserId = state.UserId, NpcName = npc, Points = points });
            await db.SaveChangesAsync();
        }

        internal Task Bag(params StackEntry[] stacks) => Save(_ => { }, row => row.InventoryJson = JsonSerializer.Serialize(stacks));

        public async ValueTask DisposeAsync()
        {
            // Presence is process-wide: the farmer must not be seen by the next test in a busy place.
            await Stand("BugLand", 1, 1);
            client.Dispose();
            await factory.DisposeAsync();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
