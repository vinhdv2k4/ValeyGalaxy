using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NpcSchedules;
using Xunit.Abstractions;

/// <summary>
/// Parity of the villagers' days with NPC.getSchedule / parseMasterSchedule / checkSchedule,
/// NPC.populateRoutesFromLocationToLocationList and PathFindController (1.5). The same files walk the villagers
/// in the game and tell the server where they can be.
/// </summary>
[Collection("Database")]
public sealed class ScheduleParityTests(ITestOutputHelper output)
{
    private static NpcPathWorld World => NpcWhereabouts.PathWorld;
    private static readonly Dictionary<string, string> Animations = JsonSerializer.Deserialize<Dictionary<string, string>>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ContentData", "AnimationDescriptions.json")))!;
    private static readonly string[] Scheduled =
        [.. NpcHome.All.Keys.Where(npc => NpcWhereabouts.ScheduleOf(npc) != null).Order(StringComparer.Ordinal)];

    private static NpcDayPlan Plan(string npc, NpcScheduleDay day) =>
        NpcScheduleRules.Plan(npc, NpcWhereabouts.ScheduleOf(npc)!, day, World, Animations.ContainsKey);

    private static int Outro(string behavior) =>
        Animations.TryGetValue(behavior, out var text) ? text.Split('/')[2].Split(' ').Length : 0;

    private static IEnumerable<NpcScheduleDay> EveryDay()
    {
        for (int day = 113; day <= 224; day++)
        foreach (bool? rain in new bool?[] { null, false, true })
        foreach (bool flags in new[] { false, true })
        foreach (int hearts in new[] { 0, 4, 6, 14 })
            yield return new NpcScheduleDay
            {
                AbsoluteDay = day, Raining = rain != null, SecondRain = rain, CommunityCenterOpen = flags,
                Flag = _ => flags, Friendship = _ => hearts * 250
            };
    }

    [Fact]
    public void EveryWalkOfEveryDayHasAWay()
    {
        Assert.Equal(30, Scheduled.Length);
        var failures = new SortedSet<string>();
        var seen = new HashSet<string>();
        foreach (string npc in Scheduled)
        foreach (var day in EveryDay())
        {
            var plan = Plan(npc, day);
            if (plan.Key == null) { failures.Add($"{npc}: no schedule on {day.Season} {day.DayOfMonth}"); continue; }
            if (!seen.Add(npc + plan.Key + plan.Walks.Count + string.Join(",", plan.Walks.Select(w => w.Location + w.Tile)))) continue;
            foreach (var (walk, i) in plan.Walks.Select((walk, i) => (walk, i)))
            {
                if (walk.Route == null) failures.Add($"{npc}/{plan.Key}: no way to {walk.Location} {walk.Tile} at {walk.Time}");
                if (i > 0 && walk.Time <= plan.Walks[i - 1].Time) failures.Add($"{npc}/{plan.Key}: {walk.Time} after {plan.Walks[i - 1].Time}");
                if (walk.Behavior != null && !walk.Behavior.StartsWith("square_") && !Animations.ContainsKey(walk.Behavior))
                    output.WriteLine($"{npc}/{plan.Key}: no animation {walk.Behavior}");
            }
            // The whole day walked: the villager ends where the last walk that started leads.
            var walker = new NpcWalker(plan, World, Outro, 1);
            walker.RunAhead(120L * NpcWalker.TicksPerStep);
            var last = plan.Walks.LastOrDefault(walk => walk.Time <= 2600);
            if (last == null) { output.WriteLine($"{npc}/{plan.Key}: stays at {plan.StartMap} {plan.StartTile}"); continue; }
            if (last.Behavior?.StartsWith("square_") == true) continue;
            if (walker.IsWalkingRoute) { output.WriteLine($"{npc}/{plan.Key}: still walking at 2:00"); continue; }
            if (walker.Map != last.Location || !walker.Tile.Equals(last.Tile))
                failures.Add($"{npc}/{plan.Key}: ends the day on {walker.Map} {walker.Tile}, not {last.Location} {last.Tile} ({last.Time})");
        }
        output.WriteLine($"{seen.Count} different days");
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    private static Dictionary<string, string> Entries(params string[] keys) => keys.ToDictionary(key => key, _ => "800 Town 1 1");

    [Fact]
    public void TheEntryIsPickedInTheOrderOfGetSchedule()
    {
        // Every rung of the ladder; each step takes the winner away. Spring 4 of year 1 is a Thursday.
        string[] ladder = ["spring_4", "4_6", "4_2", "4", "rain2", "rain", "spring_Thu_6", "spring_Thu", "Thu", "spring"];
        var day = new NpcScheduleDay { AbsoluteDay = 4, Raining = true, SecondRain = true, Friendship = _ => 6 * 250 + 249 };
        for (int i = 0; i < ladder.Length; i++)
            Assert.Equal(ladder[i], NpcScheduleRules.ChooseKey("Robin", Entries(ladder[i..]), day));
        Assert.Null(NpcScheduleRules.ChooseKey("Robin", Entries("Fri", "4_7", "summer"), day));

        // Too few hearts, no rain, the other rain.
        var dry = new NpcScheduleDay { AbsoluteDay = 4, Friendship = _ => 499 };
        Assert.Equal("4", NpcScheduleRules.ChooseKey("Robin", Entries("4_2", "4"), dry));
        Assert.Equal("Thu", NpcScheduleRules.ChooseKey("Robin", Entries("rain", "rain2", "Thu"), dry));
        Assert.Equal("rain", NpcScheduleRules.ChooseKey("Robin", Entries("rain", "rain2"),
            new NpcScheduleDay { AbsoluteDay = 4, Raining = true, SecondRain = false }));

        // Another season falls back on its name, then on spring's weekday, then on spring.
        var summer = new NpcScheduleDay { AbsoluteDay = 28 + 4 };
        Assert.Equal("summer", NpcScheduleRules.ChooseKey("Robin", Entries("summer", "spring_Thu", "spring"), summer));
        Assert.Equal("spring_Thu", NpcScheduleRules.ChooseKey("Robin", Entries("spring_Thu", "spring"), summer));

        // Pam drives as soon as the bus runs, rain or not; a date of her own comes first.
        var bus = new NpcScheduleDay { AbsoluteDay = 4, Raining = true, Flag = flag => flag == "ccVault" };
        Assert.Equal("bus", NpcScheduleRules.ChooseKey("Pam", Entries("rain", "bus", "spring"), bus));
        Assert.Equal("4", NpcScheduleRules.ChooseKey("Pam", Entries("4", "bus"), bus));

        // About half of the rainy days use the second round, and always the same ones.
        int second = Enumerable.Range(1, 400).Count(n => new NpcScheduleDay { AbsoluteDay = n }.SecondRainRoute("Abigail"));
        Assert.InRange(second, 150, 250);
    }

    [Fact]
    public void EntriesPointElsewhereByFriendshipMailAndGoto()
    {
        NpcScheduleDay Day(int day, int hearts = 0, string friend = "", params string[] flags) => new()
        {
            AbsoluteDay = day, Friendship = name => name == friend ? hearts * 250 : 0, Flag = flags.Contains
        };
        Assert.Equal("6", Plan("Abigail", Day(16)).Key);                         // GOTO 6
        Assert.Equal("11", Plan("Abigail", Day(11, 5, "Sebastian")).Key);        // NOT friendship Sebastian 6
        Assert.Equal("spring", Plan("Abigail", Day(11, 6, "Sebastian")).Key);
        Assert.Equal("11", Plan("Abigail", Day(25, 5, "Sebastian")).Key);        // NOT ... / GOTO 11
        Assert.Equal("spring", Plan("Abigail", Day(25, 6, "Sebastian")).Key);
        Assert.Equal("spring", Plan("Abigail", Day(11, 6, "Abigail")).Key);      // 11_6: GOTO spring
        Assert.Equal("Sun_normal", Plan("Shane", Day(7)).Key);                   // MAIL saloonSportsRoom
        Assert.Equal("Sun", Plan("Shane", Day(7, 0, "", "saloonSportsRoom")).Key);
        Assert.Equal("summer", Plan("Alex", Day(28 + 7)).Key);                   // Sun_normal: GOTO season
        Assert.Equal("Wed", Plan("Haley", Day(28 + 3, 6, "Haley")).Key);         // 1.5 asks no hearts of a bare weekday: Wed_6 is never used
        Assert.Equal("bus", Plan("Pam", Day(2, 0, "", "ccVault")).Key);

        // NO_SCHEDULE leaves the villager at home; a GOTO nowhere falls back on spring.
        NpcDayPlan Own(params (string Key, string Value)[] entries) => NpcScheduleRules.Plan("Robin",
            entries.ToDictionary(e => e.Key, e => e.Value), Day(1), World, Animations.ContainsKey);
        var home = Own(("Mon", "MAIL x/GOTO NO_SCHEDULE/800 ScienceHouse 8 18 2"), ("spring", "900 ScienceHouse 8 18 2"));
        Assert.Null(home.Key);
        Assert.Equal(("ScienceHouse", 21, 4, 1), (home.StartMap, home.StartTile.X, home.StartTile.Y, home.StartFacing));
        Assert.Equal("spring", Own(("Mon", "GOTO nowhere"), ("spring", "900 ScienceHouse 8 18 2/1000 ScienceHouse 8 19")).Key);
    }

    [Fact]
    public void WalksCarryTheirTimePlaceFacingAndBehaviour()
    {
        NpcDayPlan Own(int day, params (string Key, string Value)[] entries) => NpcScheduleRules.Plan("Robin",
            entries.ToDictionary(e => e.Key, e => e.Value), new NpcScheduleDay { AbsoluteDay = day }, World, Animations.ContainsKey);

        // Time 0 is the place the day starts; a walk without a map stays on the last one; the default facing is down.
        var plan = Own(1, ("spring", "0 ScienceHouse 8 18 3/900 ScienceHouse 8 20 1 square_3_3 \"Strings\\x:y\"/1000 9 18/2100 bed"));
        Assert.Equal(("ScienceHouse", 8, 18), (plan.StartMap, plan.StartTile.X, plan.StartTile.Y));
        Assert.Equal((900, 1, "square_3_3", "Strings\\x:y"), (plan.Walks[0].Time, plan.Walks[0].Facing, plan.Walks[0].Behavior, plan.Walks[0].Message));
        Assert.Equal(("ScienceHouse", 9, 18, 2), (plan.Walks[1].Location, plan.Walks[1].Tile.X, plan.Walks[1].Tile.Y, plan.Walks[1].Facing));
        // "bed" reads the end of spring, itself "bed" here: back to the start of the day, asleep.
        Assert.Equal((8, 18, Animations.ContainsKey("robin_sleep") ? "robin_sleep" : null), (plan.Walks[2].Tile.X, plan.Walks[2].Tile.Y, plan.Walks[2].Behavior));
        var bed = Own(1, ("spring", "900 ScienceHouse 8 20/2100 bed"), ("default", "900 Town 1 1/2200 ScienceHouse 21 4 1"));
        Assert.Equal((21, 4), (bed.Walks[1].Tile.X, bed.Walks[1].Tile.Y));

        // "a1200": leaves early enough to be there at noon, but never before 6:10.
        var early = Own(1, ("spring", "a1200 Saloon 33 18 0/1300 Town 47 87 0"));
        int minutes = NpcScheduleRules.TravelMinutes(early.Walks[0].Route);
        Assert.True(minutes > 0 && minutes % 10 == 0);
        int leaves = 12 * 60 - minutes;
        Assert.Equal(leaves / 60 * 100 + leaves % 60, early.Walks[0].Time);
        Assert.Equal(610, Own(1, ("spring", "a620 Saloon 33 18 0/1300 Town 47 87 0")).Walks[0].Time);

        // changeScheduleForLocationAccessibility: the Railroad opens on summer 4, Joja closes for the center.
        (string, string)[] hill = [("summer", "900 Railroad 10 40 0/1000 ScienceHouse 8 18"), ("spring", "900 Town 47 87 0/1000 ScienceHouse 8 18")];
        Assert.Equal("spring", Own(31, hill).Key);
        Assert.Equal("summer", Own(32, hill).Key);
        var sam = Plan("Sam", new NpcScheduleDay { AbsoluteDay = 113, CommunityCenterOpen = true });
        Assert.Contains(sam.Walks, walk => walk.Location == "ArchaeologyHouse" && walk.Tile.Equals(new NpcTile(40, 4)));
        Assert.Contains(Plan("Sam", new NpcScheduleDay { AbsoluteDay = 113 }).Walks, walk => walk.Location == "JojaMart");
    }

    [Fact]
    public void KentAndWillyArriveLaterAndTheWizardStaysInHisTower()
    {
        Assert.False(NpcHome.IsInTown("Kent", 112));
        Assert.True(NpcHome.IsInTown("Kent", 113));
        Assert.False(NpcHome.IsInTown("Willy", 1));
        Assert.True(NpcHome.IsInTown("Willy", 2));
        Assert.Null(NpcWhereabouts.ScheduleOf("Wizard"));
        var wizard = NpcScheduleRules.Plan("Wizard", null, new NpcScheduleDay(), World, Animations.ContainsKey);
        Assert.Equal(("WizardHouse", 3, 17, 0), (wizard.StartMap, wizard.StartTile.X, wizard.StartTile.Y, wizard.Walks.Count));
        // The locker rooms: the men's side for men only.
        Assert.DoesNotContain("BathHouse_WomensLocker", World.Route("Town", "BathHouse_Pool", female: false)!);
        Assert.DoesNotContain("BathHouse_MensLocker", World.Route("Town", "BathHouse_Pool", female: true)!);
    }

    private sealed class Farmer : INpcSurroundings
    {
        public bool Blocks, Waits;
        public bool FarmerInTheWay(int left, int top, int width, int height) => Blocks;
        public bool MustWait() => Waits;
    }

    // Two rooms of open floor with a door between them: (18, 2) on the first leads to (2, 3) on the second.
    private static readonly NpcPathWorld Rooms = new(string.Join("\n",
        new[] { "@A 20 7", "D 18 2 B 2 3" }.Concat(Enumerable.Repeat(new string('0', 20), 7))
        .Concat(["@B 20 7", "D 2 2 A 18 3"]).Concat(Enumerable.Repeat(new string('0', 20), 7))));

    private static NpcWalker Walk(params (int Time, string Map, int X, int Y, string? Behavior)[] stops)
    {
        var plan = new NpcDayPlan { StartMap = "A", StartTile = new NpcTile(2, 3), StartFacing = 2 };
        string map = "A";
        var at = plan.StartTile;
        foreach (var stop in stops)
        {
            List<NpcTile> route;
            if (stop.Map == map) route = Rooms.Path(map, at, new NpcTile(stop.X, stop.Y));
            else
                route = [.. Rooms.Path("A", at, new NpcTile(18, 2)), .. Rooms.Path("B", new NpcTile(2, 3), new NpcTile(stop.X, stop.Y))];
            plan.Walks.Add(new NpcWalk { Time = stop.Time, Location = stop.Map, Tile = new NpcTile(stop.X, stop.Y), Facing = 1,
                Behavior = stop.Behavior, Maps = [map, stop.Map], Route = route });
            map = stop.Map;
            at = new NpcTile(stop.X, stop.Y);
        }
        return new NpcWalker(plan, Rooms, _ => 0, 7);
    }

    [Fact]
    public void AVillagerWaitsForTheFarmerThenRunsThrough()
    {
        var walker = Walk((610, "A", 12, 3, null));
        var farmer = new Farmer();
        var emotes = new List<int>();
        walker.Emoted += emotes.Add;
        walker.CheckSchedule(600);
        Assert.False(walker.IsWalkingRoute);
        walker.CheckSchedule(610);
        for (int i = 0; i < 64; i++) walker.Tick(farmer);
        int x = walker.X;
        Assert.InRange(x, 2 * 64 + 120, 2 * 64 + 128);       // 2 px a tick

        farmer.Blocks = true;
        for (int i = 0; i < 170; i++) walker.Tick(farmer);
        Assert.Equal((x, false, 0), (walker.X, walker.IsMoving, emotes.Count));
        for (int i = 0; i < 20; i++) walker.Tick(farmer);     // three seconds
        Assert.Contains(Assert.Single(emotes), new[] { 8, 40 });
        for (int i = 0; i < 100; i++) walker.Tick(farmer);    // five seconds
        Assert.True(walker.IsCharging);
        x = walker.X;
        for (int i = 0; i < 10; i++) walker.Tick(farmer);
        Assert.Equal(x + 40, walker.X);                       // twice as fast, through the farmer
        for (int i = 0; i < 300; i++) walker.Tick(farmer);
        Assert.Equal((new NpcTile(12, 3), 1, false), (walker.Tile, walker.Facing, walker.IsCharging));

        // Of two villagers in each other's way one waits for the other without ever charging.
        walker = Walk((610, "A", 12, 3, null));
        walker.CheckSchedule(610);
        x = walker.X;
        for (int i = 0; i < 600; i++) walker.Tick(new Farmer { Waits = true });
        Assert.Equal((x, false), (walker.X, walker.IsCharging));
    }

    [Fact]
    public void DoorsCloseBehindAVillagerAndLateWalksAreKept()
    {
        var walker = Walk((610, "B", 10, 3, "robin_work"), (620, "B", 4, 3, null));
        var doors = new List<string>();
        var warps = new List<string>();
        walker.DoorClosed += (map, tile) => doors.Add(map + tile);
        walker.Warped += warps.Add;
        walker.CheckSchedule(610);
        for (int i = 0; i < 420; i++) walker.Tick();
        walker.CheckSchedule(620);                            // still on the way: the walk of 6:20 waits
        for (int i = 0; i < 420; i++) walker.Tick();
        Assert.Equal(["B"], warps);
        Assert.Equal(["A(18, 2)", "B(2, 2)"], doors);
        Assert.Equal((new NpcTile(10, 3), "robin_work"), (walker.Tile, walker.Behavior));
        walker.CheckSchedule(630);
        for (int i = 0; i < 420; i++) walker.Tick();
        Assert.Equal((new NpcTile(4, 3), null), (walker.Tile, walker.Behavior));
    }

    [Fact]
    public void ASquareIsStrolledInAndLeftTenMinutesLate()
    {
        var walker = Walk((610, "A", 10, 3, "square_3_3_0"), (900, "A", 3, 3, null));
        var seen = new HashSet<NpcTile>();
        int time = 600;
        void Step()
        {
            time = time % 100 == 50 ? time + 50 : time + 10;
            walker.CheckSchedule(time);
            for (int i = 0; i < 420; i++)
            {
                walker.Tick();
                if (time is > 620 and < 900) seen.Add(walker.Tile);
            }
        }
        while (time < 850) Step();
        Assert.True(seen.Count > 1);
        Assert.All(seen, tile => Assert.True(tile.X is >= 9 and <= 11 && tile.Y is >= 2 and <= 4, tile.ToString()));
        Step();                                               // 9:00: back to the middle
        Assert.Equal(new NpcTile(10, 3), walker.Tile);
        Step();                                               // 9:10: off to the next place
        Assert.Equal(new NpcTile(3, 3), walker.Tile);
    }

    [Fact]
    public void AResumedDayFindsEveryoneWhereTheyWouldBe()
    {
        foreach (string npc in new[] { "Robin", "Haley", "Linus", "Pam" })
        {
            var plan = Plan(npc, new NpcScheduleDay { AbsoluteDay = 118 });
            var lived = new NpcWalker(plan, World, Outro, 5);
            long ticks = 0;
            foreach (int stop in new[] { 3000, 14001, 29990, 41000 })
            {
                for (; ticks < stop;)
                {
                    ticks++;
                    if (ticks % NpcWalker.TicksPerStep == 0) lived.CheckSchedule(NpcWalker.TimeAt(ticks));
                    lived.Tick();
                }
                var resumed = new NpcWalker(plan, World, Outro, 5);
                resumed.RunAhead(stop);
                Assert.Equal((lived.Map, lived.X, lived.Y, lived.Behavior, lived.BehaviorTicks),
                    (resumed.Map, resumed.X, resumed.Y, resumed.Behavior, resumed.BehaviorTicks));
            }
        }
    }

    [Fact]
    public void PamAndPennyLiveInTheHouseRobinBuilds()
    {
        foreach (string npc in new[] { "Pam", "Penny" })
            for (int day = 1; day <= 28; day++)
            {
                var plan = Plan(npc, new NpcScheduleDay { AbsoluteDay = day, Flag = flag => flag == "pamHouseUpgrade" });
                Assert.All(plan.Walks, walk => Assert.True(walk.Route is { Count: > 0 }, $"{npc} {day} {walk.Time}"));
                var walker = new NpcWalker(plan, World, Outro, 5);
                bool left = false;
                for (long ticks = 1; ticks < 50400; ticks++)
                {
                    if (ticks % NpcWalker.TicksPerStep == 0) walker.CheckSchedule(NpcWalker.TimeAt(ticks));
                    walker.Tick();
                    if (walker.Map == "Town" && !left)
                    {
                        left = true;
                        Assert.InRange(walker.Tile.X, 71, 73);
                        Assert.InRange(walker.Tile.Y, 68, 70);
                    }
                }
                var end = plan.Walks[^1];
                Assert.Equal(end.Location, walker.Map);
                Assert.Equal(end.Tile, walker.Tile);
            }
    }

    [Fact]
    public async Task NobodyIsMetFromTheOtherEndOfTheValley()
    {
        // Spring 2 of year 1, a Tuesday: the hospital takes nobody but its own, the Wizard keeps to his tower.
        Assert.True(NpcWhereabouts.CanMeet("Robin", "ScienceHouse", 2));
        Assert.False(NpcWhereabouts.CanMeet("Robin", "Beach", 2));
        Assert.False(NpcWhereabouts.CanMeet("Wizard", "Town", 2));
        Assert.False(NpcWhereabouts.CanMeet("Kent", "SamHouse", 2));
        Assert.Equal("Beach", NpcWhereabouts.MapOf("Beach-NightMarket"));

        string directory = Path.Combine(Path.GetTempPath(), "doan-schedule-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "schedule.db"), "ScheduleParitySecret_2026_LongEnoughToSign");
            using var client = factory.CreateClient();
            using var registration = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("walker", "walker@example.com", "Password123!", "Password123!"));
            registration.EnsureSuccessStatusCode();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await registration.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            async Task SetDay(int day)
            {
                using var scope = factory.Services.CreateScope();
                await scope.ServiceProvider.GetRequiredService<GameDb>().PlayerStates.ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.GameDay, day).SetProperty(p => p.Version, p => p.Version + 1)
                    .SetProperty(p => p.InventoryJson, "[{\"Slot\":0,\"ItemId\":\"object_80\",\"Amount\":9}]"));
            }
            async Task At(string location, bool cutscene = false) =>
                (await client.PostAsJsonAsync("/api/world/presence/sync",
                    new WorldPlayerSyncRequest(1.5f, -1.5f, 0, 1, location, cutscene))).EnsureSuccessStatusCode();
            async Task Answers(HttpStatusCode expected, string route, object body)
            {
                using var response = await client.PostAsJsonAsync(route, body);
                string text = await response.Content.ReadAsStringAsync();
                Assert.True(expected == response.StatusCode, route + ": " + text);
                if (expected == HttpStatusCode.BadRequest)
                    Assert.Contains("không có ở đây", JsonDocument.Parse(text).RootElement.EnumerateObject().First().Value.GetString());
            }
            NpcTalkRequest To(string npc) => new(Guid.NewGuid(), npc);
            NpcGiftRequest Gift(string npc) => new(Guid.NewGuid(), npc, 0, "object_80");
            const string talk = "/api/game/npc/talk", hit = "/api/game/npc/hit", gift = "/api/game/npc/gift";

            await SetDay(2);
            await Answers(HttpStatusCode.OK, talk, To("Robin"));             // place unknown: no objection
            await At("Beach");
            await Answers(HttpStatusCode.BadRequest, talk, To("Robin"));
            await Answers(HttpStatusCode.BadRequest, hit, To("Robin"));
            await Answers(HttpStatusCode.BadRequest, gift, Gift("Robin"));
            await At("Beach", cutscene: true);
            await Answers(HttpStatusCode.OK, talk, To("Robin"));
            await At("ScienceHouse");
            await Answers(HttpStatusCode.OK, gift, Gift("Robin"));
            await Answers(HttpStatusCode.OK, hit, To("Robin"));
            await Answers(HttpStatusCode.BadRequest, talk, To("Wizard"));
            await At("WizardHouse");
            await Answers(HttpStatusCode.OK, talk, To("Wizard"));
            await At("Mine");
            await Answers(HttpStatusCode.OK, talk, To("Dwarf"));
            await At("Sewer");
            await Answers(HttpStatusCode.OK, talk, To("Krobus"));
            await At("StrangePlace");                                              // a map the schedules do not know
            await Answers(HttpStatusCode.OK, talk, To("Robin"));
            await SetDay(13);                                                // the Egg Festival
            await At("Town");
            await Answers(HttpStatusCode.OK, talk, To("Wizard"));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
