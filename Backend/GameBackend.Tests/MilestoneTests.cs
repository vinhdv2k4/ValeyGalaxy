using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FarmCutscenes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

[Collection("Database")]
public sealed class MilestoneTests
{
    [Fact]
    public async Task PrivateRoomUnlockNeedsTwoHeartsAndPersistsAfterFriendshipDrops()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-room-door-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "room.db"),
                "PrivateRoomDoorTestsSecret_2026_LongEnough");
            using var client = factory.CreateClient();
            const string username = "roomtester";
            const string password = "Password123!";
            using var registration = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest(username, "roomtester@example.com", password, password));
            registration.EnsureSuccessStatusCode();
            var account = (await registration.Content.ReadFromJsonAsync<AuthResponse>())!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", account.Token);
            var unlock = new MilestoneRequest(Guid.NewGuid(), "unlock_door", "Abigail", 1, 900, "SeedShop");
            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(13.5f, -11.5f, 0, 1, "SeedShop"))).EnsureSuccessStatusCode();

            await SetFriendship(499);
            using var locked = await client.PostAsJsonAsync("/api/game/milestones", unlock);
            Assert.Equal(HttpStatusCode.BadRequest, locked.StatusCode);
            await SetFriendship(500);
            using var opened = await client.PostAsJsonAsync("/api/game/milestones", unlock);
            opened.EnsureSuccessStatusCode();
            Assert.Contains("doorUnlockAbigail", (await opened.Content.ReadFromJsonAsync<GameSnapshot>())!.Milestones.Seen);

            await SetFriendship(0);
            using var reconnected = factory.CreateClient();
            using var login = await reconnected.PostAsJsonAsync("/api/auth/login", new LoginRequest(username, password));
            login.EnsureSuccessStatusCode();
            reconnected.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await login.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            var saved = (await reconnected.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
            Assert.Single(saved.Milestones.Seen, id => id == "doorUnlockAbigail");
            Assert.DoesNotContain("doorUnlockPierre", saved.Milestones.Seen);

            async Task SetFriendship(int points)
            {
                using var scope = factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var user = await db.Users.SingleAsync(u => u.Username == username);
                var friend = await db.NpcFriendships.SingleOrDefaultAsync(f => f.UserId == user.Id && f.NpcName == "Abigail");
                if (friend == null)
                {
                    friend = new NpcFriendship { UserId = user.Id, NpcName = "Abigail" };
                    db.NpcFriendships.Add(friend);
                }
                friend.Points = points;
                await db.SaveChangesAsync();
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task SkippingRestoresTheStageBeforeAskingForTheRequiredBranch()
    {
        var services = new TestPresentation();
        var script = new EventScript
        {
            id = "choice", defaultName = "Milo",
            endPosition = new() { x = 42, y = 36 }, skipPosition = new() { x = 43, y = 36 },
            commands = [
                new() { type = "fade" },
                new() { type = "question", friendshipNpc = "Marnie",
                    options = [new() { label = "Dog", value = "dog", friendshipDelta = 50 },
                               new() { label = "Decline", value = "decline" }] }]
        };
        var repository = new EventRepository(new EventScriptFile { events = [script] },
            new EventConditionFactory(), new EventCommandFactory());
        var runner = new CutsceneRunner();
        var context = new EventExecutionContext(repository.Events[0], new Dictionary<string, ICutsceneActor>(),
            services, services, services, runner.State);

        Task run = runner.RunAsync(context, services, ending =>
        {
            Assert.Equal(EventEnding.Skipped, ending);
            Assert.Equal(43f, context.EventData.ExitTile(ending)?.X);
            services.Calls.Add("restore");
        }, CancellationToken.None);
        Assert.Equal(GameMode.CutscenePlaying, runner.Mode);
        runner.Skip();
        await run.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(new[] { "fade", "restore", "choose", "name", "choice:dog:Milo:Marnie:50" }, services.Calls);
        Assert.Equal(GameMode.NormalGameplay, runner.Mode);
        Assert.Equal(42f, context.EventData.ExitTile(EventEnding.Completed)?.X);
        Assert.Null(context.EventData.ExitTile(EventEnding.Interrupted));
    }

    [Fact]
    public async Task ServerMilestonesUseEarnedRevenueCopperDayAndSixPaidRooms()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-milestones-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string database = Path.Combine(directory, "milestones.db");
        string? previous = Environment.GetEnvironmentVariable("GAME_DB_PATH");
        Environment.SetEnvironmentVariable("GAME_DB_PATH", database);
        try
        {
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseEnvironment("Testing"));
            using var client = factory.CreateClient();
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                Assert.Equal(database, db.Database.GetDbConnection().DataSource);
            }
            string username = "milestone_" + Guid.NewGuid().ToString("N")[..8];
            var registration = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest(username, username + "@example.com", "Password123!", "Password123!"));
            registration.EnsureSuccessStatusCode();
            var account = await registration.Content.ReadFromJsonAsync<JsonElement>();
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", account.GetProperty("token").GetString());
            var initial = await State();
            Assert.Empty(initial.Milestones.Seen);
            await Reject(Complete("pet_adoption", 1, 600, "Farm", "dog", "Milo"));
            await EditState(state => { state.TotalEarnings = 25_000; state.Money = 50_000; state.BagSize = 36; });
            await Reject(Complete("pet_adoption", 1, 600, "Farm", "dog", "Milo") with { Rain = true });
            var adopt = Complete("pet_adoption", 1, 600, "Farm", "dog", "Milo");
            await Apply(adopt);
            var replay = await Apply(adopt with { RequestId = Guid.NewGuid(), Choice = "cat", Name = "Luna" });
            Assert.Equal("dog", replay.Milestones.Pet);
            Assert.Equal("Milo", replay.Milestones.PetName);
            Assert.Equal(50, Assert.Single(replay.Milestones.Friends, friend => friend.Npc == "Marnie").Points);
            // Pet.checkAction: 12 friendship once a day; the watering can fills the bowl for the day.
            var petted = await Apply(new MilestoneRequest(Guid.NewGuid(), "pet", "pet", 1, 700, "Farm"));
            Assert.Equal(12, petted.Milestones.PetFriendship);
            Assert.Equal(1, petted.Milestones.PetLastPettedDay);
            Assert.Equal(12, (await Apply(new MilestoneRequest(Guid.NewGuid(), "pet", "pet", 1, 710, "Farm")))
                .Milestones.PetFriendship);
            // Farm.performToolAction: the can reaches the bowl (53-54, 7-8) from in front of it.
            await Presence("Farm", 54f, -9.5f);
            Assert.Equal(1, (await Apply(new MilestoneRequest(Guid.NewGuid(), "water_pet_bowl", "pet_bowl", 1, 720, "Farm")))
                .Milestones.PetBowlWateredDay);
            Guid userId = Guid.Empty;
            await EditState(state => userId = state.UserId);
            bool rainOnDay2 = DailyEvents.FarmWeather.IsRain(
                DailyEvents.FarmWeather.ForDay(2, userId, DailyEventTests.LoadCalendar()));
            Assert.Equal("mushrooms", (await Apply(Complete("farm_cave", 1, 600, "Farm", "mushrooms"))).Milestones.Cave);
            // FarmCave.setUpMushroomHouse: the boxes are empty until the next morning.
            Assert.Empty((await State()).Milestones.CaveItems!);

            await Presence("1", 5.5f, -5.5f);
            var mined = await client.PostAsJsonAsync("/api/game/resources/collect",
                new CollectResourceRequest(Guid.NewGuid(), "1", 5, 5, "copper_ore", 2));
            mined.EnsureSuccessStatusCode();
            Assert.Equal(1, (await State()).Milestones.FirstCopperDay);
            await Reject(Complete("furnace_blueprint", 1, 600, "Farm"));
            (await client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), 2)))
                .EnsureSuccessStatusCode();
            // Pet.dayUpdate: yesterday's full bowl is worth 6 more, unless the rain keeps the pet indoors.
            Assert.Equal(rainOnDay2 ? 12 : 18, (await State()).Milestones.PetFriendship);
            // Object.DayUpdate for each Mushroom Box: all six grew one overnight; each is picked alone.
            string[] mushrooms = ["object_404", "object_420", "object_257", "object_281", "object_422"];
            var boxes = (await State()).Milestones.CaveItems!;
            Assert.Equal(6, boxes.Length);
            Assert.All(boxes, item => Assert.Contains(item.ItemId, mushrooms));
            var box = boxes.Single(item => item.X == 4 && item.Y == 5);
            await Presence("FarmCave", 4.5f, -4.5f);
            var pick = new MilestoneRequest(Guid.NewGuid(), "harvest", "4,5", 2, 600, "FarmCave");
            Assert.Equal(5, (await Apply(pick)).Milestones.CaveItems!.Length);
            Assert.Equal(5, (await Apply(pick with { RequestId = Guid.NewGuid() })).Milestones.CaveItems!.Length);
            Assert.Single((await State()).Inventory, item => item.ItemId == box.ItemId && item.Amount == 1);
            Assert.Contains("furnace_blueprint", (await Apply(Complete("furnace_blueprint", 2, 600, "Farm"))).Milestones.Seen);
            // Event.command_speak: the villagers who talked in these scenes are met.
            await EditState(state => Assert.Superset(new HashSet<string> { "Marnie", "Demetrius", "Clint" },
                PlayerProgress.FromJson(state.ProgressJson).MetNpcs.ToHashSet()));

            var calendar = DailyEventTests.LoadCalendar();
            int openingDay = 5;
            await EditState(state =>
            {
                while (DailyEvents.FarmWeather.IsRain(DailyEvents.FarmWeather.ForDay(openingDay, state.UserId, calendar)))
                    openingDay++;
                state.GameDay = openingDay;
                var progress = PlayerProgress.FromJson(state.ProgressJson);
                progress.DailyEvents["community_center"] = 5;
                state.ProgressJson = JsonSerializer.Serialize(progress);
            });
            await Reject(Complete("community_opening", openingDay, 900, "CommunityCenter"));
            await Presence("CommunityCenter", 30.5f, -17.5f);
            // A room is only restored by its bundles (CommunityCenterParityTests), never by a handful of items at once.
            foreach (var room in initial.Milestones.Rooms)
                await Reject(new MilestoneRequest(Guid.NewGuid(), "donate", room.Id, openingDay, 900, "CommunityCenter"));
            await EditState(state =>
            {
                var progress = PlayerProgress.FromJson(state.ProgressJson);
                foreach (var room in initial.Milestones.Rooms) progress.Milestones.Rooms.Add(room.Id);
                state.ProgressJson = JsonSerializer.Serialize(progress);
            });
            await Reject(Complete("community_opening", openingDay, 900, "Town"));
            var opened = await Apply(Complete("community_opening", openingDay, 900, "CommunityCenter"));
            Assert.All(opened.Milestones.Rooms, room => Assert.True(room.Done));
            Assert.Equal(50_000, opened.Money);
            // Event 191393's trophy.
            Assert.Single(opened.Inventory, stack => stack.ItemId == "big_craftable_116");
            var joja = await client.PostAsJsonAsync("/api/game/buy",
                new BuyRequest(Guid.NewGuid(), "seeds_parsnip", 1, "JojaMart"));
            Assert.Equal(HttpStatusCode.BadRequest, joja.StatusCode);

            await EditState(state => state.GameDay = 225);
            await Reject(Complete("grandpa_evaluation", 225, 1900, "Farm"));
            await EditState(state =>
            {
                state.TotalEarnings = 1_000_000;
                state.SkillsJson = "[15000,15000,15000,15000,15000]";
            });
            Assert.Equal(4, (await Apply(Complete("grandpa_evaluation", 225, 2000, "Farm"))).Milestones.Candles);

            async Task<GameSnapshot> State() => (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
            async Task<GameSnapshot> Apply(MilestoneRequest action)
            {
                if (action.Action == "complete") await Presence(action.Location!, 5.5f, -5.5f);
                var response = await client.PostAsJsonAsync("/api/game/milestones", action);
                Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
                return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
            }
            async Task Reject(MilestoneRequest action)
            {
                if (action.Action == "complete") await Presence(action.Location!, 5.5f, -5.5f);
                Assert.Equal(HttpStatusCode.BadRequest,
                    (await client.PostAsJsonAsync("/api/game/milestones", action)).StatusCode);
            }
            async Task Presence(string location, float x, float y) =>
                (await client.PostAsJsonAsync("/api/world/presence/sync", new { location, x, y, facingX = 0, facingY = -1 }))
                .EnsureSuccessStatusCode();
            async Task EditState(Action<PlayerState> change)
            {
                using var scope = factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var user = await db.Users.SingleAsync(user => user.Username == username);
                var state = await db.PlayerStates.SingleAsync(state => state.UserId == user.Id);
                change(state);
                await db.SaveChangesAsync();
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("GAME_DB_PATH", previous);
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task FruitBatsLeaveFruitThatIsPickedAsForage()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-bat-cave-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "cave.db"),
                "BatCaveTestsSecret_2026_LongEnoughToSign");
            using var client = factory.CreateClient();
            const string username = "batcavetester";
            using var registration = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest(username, "batcave@example.com", "Password123!", "Password123!"));
            registration.EnsureSuccessStatusCode();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await registration.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            // The save is created on the first read.
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var user = await db.Users.SingleAsync(u => u.Username == username);
                var state = await db.PlayerStates.SingleAsync(s => s.UserId == user.Id);
                var progress = PlayerProgress.FromJson(state.ProgressJson);
                progress.Milestones.Cave = "bats";
                state.ProgressJson = JsonSerializer.Serialize(progress);
                state.BagSize = 36;
                await db.SaveChangesAsync();
            }

            // FarmCave.DayUpdate: a 66% roll a fruit, every morning; they pile up until picked.
            GameSnapshot snapshot = (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
            string[] fruit = ["object_296", "object_396", "object_406", "object_410", "object_613",
                "object_634", "object_635", "object_636", "object_637", "object_638"];
            for (int day = 2; day <= 12 && snapshot.Milestones.CaveItems!.Length == 0; day++)
            {
                (await client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day)))
                    .EnsureSuccessStatusCode();
                snapshot = (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
            }
            var lying = snapshot.Milestones.CaveItems!;
            Assert.NotEmpty(lying);
            Assert.All(lying, item =>
            {
                Assert.Contains(item.ItemId, fruit);
                Assert.True(item.Y == 4 ? item.X is >= 4 and <= 8 : item.Y is >= 5 and <= 9 && item.X is >= 2 and <= 10);
            });

            var first = lying[0];
            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new { location = "FarmCave", x = first.X + 0.5f, y = 0.5f - first.Y, facingX = 0, facingY = -1 }))
                .EnsureSuccessStatusCode();
            int foragingBefore = snapshot.SkillExperience[2];
            using var picked = await client.PostAsJsonAsync("/api/game/milestones",
                new MilestoneRequest(Guid.NewGuid(), "harvest", $"{first.X},{first.Y}", snapshot.GameDay, 900, "FarmCave"));
            Assert.True(picked.IsSuccessStatusCode, await picked.Content.ReadAsStringAsync());
            var after = (await picked.Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.Equal(lying.Length - 1, after.Milestones.CaveItems!.Length);
            Assert.Equal(foragingBefore + 7, after.SkillExperience[2]);
            Assert.Contains(after.Inventory, stack => stack.ItemId.StartsWith(first.ItemId, StringComparison.Ordinal));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    private static MilestoneRequest Complete(string id, int day, int time, string location,
        string? choice = null, string? name = null) =>
        new(Guid.NewGuid(), "complete", id, day, time, location, Choice: choice, Name: name);

    private sealed class TestPresentation : IDialogueDisplayService, IAudioService, ICameraService, IEventProgressTracker
    {
        public List<string> Calls { get; } = new();
        public bool HasSeen(string id) => false;
        public bool HasMail(string id) => false;
        public Task SpeakAsync(string speaker, string text, int portrait, CancellationToken ct) => Task.CompletedTask;
        public Task<int> ChooseAsync(string title, IReadOnlyList<string> options, CancellationToken ct)
        { Calls.Add("choose"); return Task.FromResult(0); }
        public Task<string> AskNameAsync(string title, string initialName, CancellationToken ct)
        { Calls.Add("name"); return Task.FromResult(initialName); }
        public void PlaySound(string cue) { }
        public void PlayMusic(string cue) { }
        public Task FadeAsync(bool toBlack, float seconds, CancellationToken ct)
        { Calls.Add("fade"); return Task.Delay(Timeout.Infinite, ct); }
        public Task CompleteAsync(string id, string choice, string name, string friendshipNpc,
            int friendshipDelta, CancellationToken ct)
        { Calls.Add($"{id}:{choice}:{name}:{friendshipNpc}:{friendshipDelta}"); return Task.CompletedTask; }
    }
}
