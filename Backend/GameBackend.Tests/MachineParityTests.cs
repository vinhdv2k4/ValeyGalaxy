using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Parity module 16: machines and artisan goods against Object.cs, Cask.cs and WoodChipper.cs.</summary>
[Collection("Database")]
public sealed class MachineParityTests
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

        public Task Bag(params (string Id, int Amount)[] items) => Edit((state, _) =>
            state.InventoryJson = JsonSerializer.Serialize(items.Select((item, slot) =>
                new StackEntry { Slot = slot, ItemId = item.Id, Amount = item.Amount }).ToList()));

        /// <summary>A machine on the farm at (x, 20) with the farmer beside it.</summary>
        public async Task<Guid> Machine(int index, string? output = null, long readyAt = 0, string? variant = null, int count = 1,
            string location = "Farm", int x = 40)
        {
            var id = Guid.NewGuid();
            await Edit((_, progress) =>
            {
                progress.PlacedObjects.RemoveAll(item => item.Location == location && item.X == x && item.Y == 20);
                progress.PlacedObjects.Add(new PlacedObject(id, "big_craftable_" + index, location, x, 20, output, readyAt, count, variant));
            });
            await StandAt(location, x, 19);
            return id;
        }

        public async Task StandAt(string location, int x, int y) =>
            (await Client.PostAsJsonAsync("/api/world/presence/sync",
                new { location, x = x + 0.5f, y = 0.5f - y, facingX = 0, facingY = -1 })).EnsureSuccessStatusCode();

        /// <summary>Null when it went well, else the error.</summary>
        public async Task<string?> Act(string action, Guid id, string? itemId = null, int minute = 600)
        {
            using var response = await Client.PostAsJsonAsync("/api/game/objects/" + action,
                new ObjectActionRequest(Guid.NewGuid(), id.ToString(), itemId, minute));
            return response.IsSuccessStatusCode ? null
                : (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString();
        }

        public async Task Ok(string action, Guid id, string? itemId = null, int minute = 600) =>
            Assert.Null(await Act(action, id, itemId, minute));

        public async Task<string?> Place(string itemId, string location, int x, int y, string? variant = null, int minute = 600)
        {
            using var response = await Client.PostAsJsonAsync("/api/game/objects/place",
                new PlaceObjectRequest(Guid.NewGuid(), itemId, location, x, y, variant, minute));
            return response.IsSuccessStatusCode ? null
                : (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString();
        }

        public async Task<GameSnapshot> State() => (await Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
        public async Task<PlacedObject> Placed(Guid id) => (await State()).PlacedObjects.Single(item => item.Id == id);
        public async Task<int> Held(string itemId) =>
            (await State()).Inventory.Where(stack => stack.ItemId == itemId).Sum(stack => stack.Amount);

        public async Task Advance(int day, int bedTime = 0) =>
            (await Client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day, BedTime: bedTime)))
                .EnsureSuccessStatusCode();
    }

    private static async Task<World> Start(string name, bool realClock = false)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-machine-parity-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "machines.db"),
            "MachineParityTestsSecret_2026_LongEnoughToSign",
            builder => builder.UseSetting("Game:BoundMachineClock", realClock ? "true" : "false"));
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
        await world.Edit((state, _) => state.BagSize = 36);
        return world;
    }

    private static long At(int day, int minute) => (long)day * 1440 + minute;

    // ── The rules alone ──────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(600, 30, 0, 630)]          // the same day
    [InlineData(360, 1200, 0, 1560)]       // the last tick, 26:00
    [InlineData(360, 1210, 1, 360)]        // during the night: ready at dawn
    [InlineData(600, 1600, 1, 600)]        // one machine day
    [InlineData(1320, 1750, 1, 1470)]      // beer started at 22:00 is done at 0:30 the next night
    [InlineData(600, 10000, 6, 1000)]      // wine: 6 days 6 h 40, not 10000 / 1440
    [InlineData(1500, 400, 1, 360)]
    public void AMachineDayHas1600Minutes(int start, int minutes, int days, int minute) =>
        Assert.Equal(At(5 + days, minute), MachineRules.ReadyAt(5, start, minutes));

    private static MachineInput Item(int index, int stack = 1, int quality = 0, int coal = 0, int from = -1) => new()
    {
        Index = index, Stack = stack, Quality = quality, Coal = coal, PreservedFrom = from,
        Category = GameObjectData.TryGet(index, out var info) ? info.Category : 0
    };

    [Theory]
    [InlineData(12, 262, 346, 1, 0, 1750)]
    [InlineData(12, 304, 303, 1, 0, 2250)]
    [InlineData(12, 340, 459, 1, 0, 600)]
    [InlineData(12, 433, 395, 1, 0, 120)]
    [InlineData(12, 815, 614, 1, 0, 180)]
    [InlineData(12, 396, 348, 1, 0, 10000)]   // Spice Berry: every fruit (-79)
    [InlineData(12, 259, 350, 1, 0, 6000)]    // Fiddlehead Fern: every vegetable (-75)
    [InlineData(15, 414, 344, 1, 0, 4000)]    // Crystal Fruit
    [InlineData(15, 815, 342, 1, 0, 4000)]
    [InlineData(15, 829, 342, 1, 0, 4000)]    // Ginger
    [InlineData(16, 186, 424, 1, 2, 200)]
    [InlineData(16, 436, 426, 1, 0, 200)]
    [InlineData(24, 289, 306, 10, 0, 180)]
    [InlineData(24, 928, 306, 3, 2, 180)]
    [InlineData(24, 305, 308, 1, 0, 180)]
    [InlineData(19, 270, 247, 1, 0, 1000)]
    [InlineData(19, 421, 247, 1, 0, 60)]
    [InlineData(19, 431, 247, 1, 0, 3200)]
    [InlineData(19, 430, 432, 1, 0, 360)]
    [InlineData(13, 80, 338, 1, 0, 90)]
    [InlineData(13, 82, 338, 3, 0, 90)]       // Fire Quartz: three
    [InlineData(13, 378, 334, 1, 0, 30)]
    [InlineData(13, 386, 337, 1, 0, 480)]
    [InlineData(13, 458, 277, 1, 0, 10)]      // Bouquet: Wilted Bouquet
    [InlineData(13, 909, 910, 1, 0, 560)]
    [InlineData(20, 170, 338, 1, 0, 60)]
    [InlineData(114, 388, 382, 1, 0, 30)]
    public void WhatMachinesMakeOfAnItem(int machine, int input, int output, int count, int quality, int minutes)
    {
        var item = Item(input, stack: 99, coal: 1);
        Assert.Equal(MachineRefusal.None, MachineRules.Check(machine, item, out _));
        var made = MachineRules.Make(machine, item, new Random(1));
        Assert.Equal((output, count, quality, minutes), (made.Index, made.Count, made.Quality, MachineRules.Minutes(machine, item)));
    }

    [Fact]
    public void OnlyTheHeldStackCountsAndTheFurnaceAsksForCoalFirst()
    {
        MachineRefusal Check(int machine, MachineInput item) => MachineRules.Check(machine, item, out _);
        Assert.Equal(MachineRefusal.NeedsFiveBeans, Check(MachineRules.Keg, Item(433, 4)));
        // Object.performObjectDropInAction looks for coal before it looks at what is held.
        Assert.Equal(MachineRefusal.NeedsCoal, Check(MachineRules.Furnace, Item(24, 1)));
        Assert.Equal(MachineRefusal.NeedsFiveOre, Check(MachineRules.Furnace, Item(378, 4, coal: 1)));
        Assert.Equal(MachineRefusal.NeedsFiveOre, Check(MachineRules.Furnace, Item(24, 1, coal: 1)));
        Assert.Equal(MachineRefusal.Ignored, Check(MachineRules.Furnace, Item(24, 5, coal: 1)));
        Assert.Equal(MachineRefusal.NeedsTenWood, Check(MachineRules.CharcoalKiln, Item(388, 9)));
        Assert.Equal(MachineRefusal.NeedsTenWood, Check(MachineRules.CharcoalKiln, Item(24, 50)));
        Assert.Equal(MachineRefusal.NeedsHundredSlime, Check(MachineRules.SlimeEggPress, Item(766, 99)));
        Assert.Equal(MachineRefusal.NeedsFiveBones, Check(MachineRules.BoneMill, Item(881, 4)));
        Assert.Equal(MachineRefusal.None, Check(MachineRules.BoneMill, Item(820)));
        Assert.Equal(MachineRefusal.Ignored, Check(MachineRules.GeodeCrusher, Item(275, coal: 1)));
        Assert.Equal(MachineRefusal.Ignored, Check(MachineRules.Crystalarium, Item(74)));
        Assert.Equal(MachineRefusal.Ignored, Check(MachineRules.SeedMaker, Item(433)));
        Assert.Equal(MachineRefusal.Ignored, Check(MachineRules.SeedMaker, Item(771)));
        Assert.Equal(6000, MachineRules.Minutes(MachineRules.PreservesJar, Item(812, from: 698)));
        Assert.Equal(4000, MachineRules.Minutes(MachineRules.PreservesJar, Item(812, from: 128)));
    }

    private static Dictionary<int, (double Share, int Least, int Most)> Roll(int machine, MachineInput item, int times = 40000)
    {
        var random = new Random(20261219);
        return Enumerable.Range(0, times).Select(_ => MachineRules.Make(machine, item, random)).GroupBy(made => made.Index)
            .ToDictionary(group => group.Key, group => (group.Count() / (double)times, group.Min(m => m.Count), group.Max(m => m.Count)));
    }

    [Fact]
    public void RandomProductsRollLikeTheOriginal()
    {
        var trash = Roll(MachineRules.RecyclingMachine, Item(168));
        Assert.Equal((0.30, 0.21, 0.49), (Math.Round(trash[382].Share, 2), Math.Round(trash[380].Share, 2), Math.Round(trash[390].Share, 2)));
        Assert.Equal((1, 3), (trash[390].Least, trash[390].Most));
        var wood = Roll(MachineRules.RecyclingMachine, Item(169));
        Assert.Equal(0.25, wood[382].Share, 2);
        var paper = Roll(MachineRules.RecyclingMachine, Item(172));
        Assert.Equal(0.10, paper[428].Share, 2);
        Assert.Equal((3, 3), (paper[93].Least, paper[93].Most));

        var seeds = Roll(MachineRules.SeedMaker, Item(24), 200000);
        Assert.Equal((1, 3), (seeds[472].Least, seeds[472].Most));
        Assert.InRange(seeds[499].Share, 0.004, 0.006);
        Assert.InRange(seeds[770].Share, 0.018, 0.022);
        Assert.Equal((1, 4), (seeds[770].Least, seeds[770].Most));

        var slime = Roll(MachineRules.SlimeEggPress, Item(766, 100));
        Assert.Equal((0.05, 0.095), (slime[439].Share, slime[437].Share), new Near(0.01));
        Assert.Equal((0.214, 0.641), (slime[413].Share, slime[680].Share), new Near(0.01));

        var bones = Roll(MachineRules.BoneMill, Item(881, 5));
        Assert.Equal((3, 6), (bones[466].Least, bones[466].Most));
        Assert.Equal((10, 20), (bones[369].Least, bones[369].Most));
        Assert.Equal(4, bones.Count);

        var chips = Roll(MachineRules.WoodChipper, Item(709));
        Assert.Equal((5, 20), (chips[388].Least, chips[388].Most));
        Assert.InRange(chips.Where(made => made.Key != 388).Sum(made => made.Value.Share), 0.015, 0.025);

        double Second(int quality) => Enumerable.Range(0, 20000).Count(seed =>
            MachineRules.Make(MachineRules.Loom, Item(440, quality: quality), new Random(seed * 31)).Count == 2) / 20000.0;
        Assert.Equal(0, Second(0));
        Assert.InRange(Second(1), 0.08, 0.12);
        Assert.InRange(Second(4), 0.47, 0.53);
    }

    private sealed class Near(double by) : IEqualityComparer<(double, double)>
    {
        public bool Equals((double, double) a, (double, double) b) => Math.Abs(a.Item1 - b.Item1) < by && Math.Abs(a.Item2 - b.Item2) < by;
        public int GetHashCode((double, double) value) => 0;
    }

    // ── Loading and collecting ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheHeldStackPaysWithItsOwnQuality()
    {
        using var world = await Start("heldstack");
        var keg = await world.Machine(MachineRules.Keg);
        await world.Bag(("object_433", 4), ("object_433@1", 3));
        // Seven beans in two stacks are not five in the hand.
        Assert.Equal(MachineRules.Message(MachineRefusal.NeedsFiveBeans), await world.Act("load", keg, "object_433"));
        await world.Bag(("parsnip", 5), ("parsnip@2", 2));
        await world.Ok("load", keg, "parsnip@2");
        Assert.Equal((5, 1), (await world.Held("parsnip"), await world.Held("parsnip@2")));
        int day = (await world.State()).GameDay;
        var placed = await world.Placed(keg);
        Assert.Equal(("object_350#parsnip", MachineRules.ReadyAt(day, 600, 6000)), (placed.Output, placed.ReadyAt));
        Assert.Equal("Máy đang bận.", await world.Act("load", keg, "parsnip"));

        // Coffee and oil come out as the items the shops and recipes know.
        keg = await world.Machine(MachineRules.Keg);
        await world.Bag(("object_433", 6));
        await world.Ok("load", keg, "object_433");
        await world.Ok("collect", keg, minute: 720);
        Assert.Equal((1, 1), (await world.Held("coffee"), await world.Held("object_433")));
        var oil = await world.Machine(MachineRules.OilMaker);
        await world.Bag(("object_421", 1));
        await world.Ok("load", oil, "object_421", 720);
        await world.Ok("collect", oil, minute: 780);
        Assert.Equal(1, await world.Held("oil"));
    }

    [Fact]
    public async Task FurnaceBurnsOneCoalAndNeedsFiveInOneStack()
    {
        using var world = await Start("smelter");
        var furnace = await world.Machine(MachineRules.Furnace);
        await world.Bag(("copper_ore", 10));
        Assert.Equal(MachineRules.Message(MachineRefusal.NeedsCoal), await world.Act("load", furnace, "copper_ore"));
        await world.Bag(("copper_ore", 10), ("coal", 2), ("object_82", 1));
        await world.Ok("load", furnace, "copper_ore");
        Assert.Equal((5, 1), (await world.Held("copper_ore"), await world.Held("coal")));
        Assert.Equal("Chưa xong.", await world.Act("collect", furnace, minute: 620));
        await world.Ok("collect", furnace, minute: 630);
        Assert.Equal(1, await world.Held("object_334"));
        Assert.Null((await world.Placed(furnace)).Output);
        await world.Ok("load", furnace, "object_82", 630);
        Assert.Equal(("object_338", 3), ((await world.Placed(furnace)).Output, (await world.Placed(furnace)).OutputCount));
    }

    [Fact]
    public async Task AFullBagLeavesTheProductInTheMachine()
    {
        using var world = await Start("fullbag");
        var press = await world.Machine(MachineRules.CheesePress, "object_424", 1);
        await world.Edit((state, _) => state.BagSize = 12);
        await world.Bag(Enumerable.Range(0, 12).Select(i => ("object_" + (16 + i * 2), 1)).ToArray());
        Assert.Equal("Túi đồ đã đầy.", await world.Act("collect", press));
        Assert.Equal("object_424", (await world.Placed(press)).Output);
    }

    [Fact]
    public async Task GeodeCrusherAndDeconstructorUseTheGamesOwnTables()
    {
        using var world = await Start("crusher");
        var crusher = await world.Machine(MachineRules.GeodeCrusher);
        await world.Bag(("object_535", 2), ("coal", 1));
        await world.Ok("load", crusher, "object_535");
        Assert.Equal((1, 0), (await world.Held("object_535"), await world.Held("coal")));
        Assert.NotNull((await world.Placed(crusher)).Output);
        await world.Edit((_, progress) => Assert.Equal(1, progress.GeodesCracked));

        // A Keg (30 wood, 1 copper bar, 1 iron bar, 1 oak resin): the resin is worth most (150g).
        var deconstructor = await world.Machine(MachineRules.Deconstructor);
        await world.Bag(("big_craftable_12", 1), ("object_710", 1), ("parsnip", 1));
        Assert.Equal(MachineRules.Message(MachineRefusal.CannotDeconstruct), await world.Act("load", deconstructor, "parsnip"));
        await world.Ok("load", deconstructor, "big_craftable_12");
        Assert.Equal(("object_725", 1), ((await world.Placed(deconstructor)).Output, (await world.Placed(deconstructor)).OutputCount));
        await world.Ok("collect", deconstructor, minute: 660);
        await world.Ok("load", deconstructor, "object_710", 660);
        Assert.Equal(("object_334", 2), ((await world.Placed(deconstructor)).Output, (await world.Placed(deconstructor)).OutputCount));
    }

    [Fact]
    public async Task FairyDustFinishesAMachineAndRaisesACaskOneQuality()
    {
        using var world = await Start("fairydust");
        int day = (await world.State()).GameDay;
        var jar = await world.Machine(MachineRules.PreservesJar, "object_344#object_398", At(day + 3, 600));
        await world.Bag(("object_872", 3));
        await world.Ok("load", jar, "object_872", 700);
        await world.Ok("collect", jar, minute: 700);
        Assert.Equal(1, await world.Held("object_344#object_398"));
        // Nothing to hurry in an empty machine.
        Assert.NotNull(await world.Act("load", jar, "object_872", 700));
        var cask = await world.Machine(163, "object_348#object_398@1", long.MaxValue, "30");
        await world.Ok("load", cask, "object_872", 700);
        Assert.Equal("object_348#object_398@2", (await world.Placed(cask)).Output);
        await world.Ok("load", cask, "object_872", 700);
        Assert.Equal(("object_348#object_398@4", At(day, 710)), ((await world.Placed(cask)).Output, (await world.Placed(cask)).ReadyAt));
        Assert.Equal(0, await world.Held("object_872"));
    }

    // ── The clock ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheClockCannotBeTurnedBackAndEndsAt26()
    {
        using var world = await Start("clockback");
        int day = (await world.State()).GameDay;
        var kiln = await world.Machine(MachineRules.CharcoalKiln);
        await world.Bag(("wood", 30));
        Assert.Equal("Thời gian không hợp lệ.", await world.Act("load", kiln, "wood", 1570));
        await world.Ok("load", kiln, "wood", 1000);
        await world.Ok("collect", kiln, minute: 1030);
        // Loading "in the morning" again does not buy another day of work.
        await world.Ok("load", kiln, "wood", 400);
        Assert.Equal(At(day, 1060), (await world.Placed(kiln)).ReadyAt);
    }

    [Fact]
    public async Task InProductionTheClockRunsNoFasterThanRealTime()
    {
        using var world = await Start("clockfast", realClock: true);
        var keg = await world.Machine(MachineRules.Keg);
        await world.Bag(("object_340", 1));
        await world.Edit((_, progress) => progress.LastDayAdvancedUtc = DateTime.UtcNow.AddSeconds(-70));
        await world.Ok("load", keg, "object_340", 400);
        // 70 seconds into the day are 100 minutes, and half an hour is let pass: 8:10 at the latest.
        Assert.Equal("Chưa xong.", await world.Act("collect", keg, minute: 1560));
        await world.Edit((_, progress) => progress.LastDayAdvancedUtc = DateTime.UtcNow.AddSeconds(-700));
        await world.Ok("collect", keg, minute: 1010);
    }

    // ── Producers and mornings ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task TappersSolarPanelsAndBeeHousesKeepTheirDays()
    {
        using var world = await Start("producers");
        int day = (await world.State()).GameDay;
        foreach (var (tree, product, days, heavy) in new[] { ("oak", 725, 7, 3), ("maple", 724, 9, 4), ("pine", 726, 5, 2) })
        {
            await world.Bag(("big_craftable_105", 1), ("big_craftable_264", 1));
            await world.StandAt("Farm", 40, 19);
            Assert.Null(await world.Place("big_craftable_105", "Farm", 40, 20, tree));
            Assert.Null(await world.Place("big_craftable_264", "Farm", 41, 20, tree, 1500));
            var placed = (await world.State()).PlacedObjects.ToDictionary(item => item.X);
            Assert.Equal(("object_" + product, At(day + days, 360)), (placed[40].Output, placed[40].ReadyAt));
            Assert.Equal(("object_" + product, At(day + heavy, 360)), (placed[41].Output, placed[41].ReadyAt));
            await world.Edit((_, progress) => progress.PlacedObjects.Clear());
        }

        await world.Bag(("big_craftable_231", 1), ("big_craftable_10", 1));
        Assert.Null(await world.Place("big_craftable_231", "Farm", 40, 20));
        // Minutes do not move a solar panel: seven mornings without rain do.
        for (int sunny = 1; sunny <= 7; sunny++)
        {
            if (sunny == 4)
            {
                int wet = day + 1;
                await world.Edit((_, progress) => progress.WeatherOverrides[wet] = DailyEvents.FarmWeather.Rain);
                await world.Advance(++day);
            }
            int next = day + 1;
            await world.Edit((_, progress) => progress.WeatherOverrides[next] = DailyEvents.FarmWeather.Clear);
            Assert.True((await world.State()).PlacedObjects.Single(item => item.Location == "Farm").ReadyAt > At(day, 1560));
            await world.Advance(++day);
        }
        Assert.Equal(("object_787", At(day, 360)), ((await world.State()).PlacedObjects.Single(item => item.Location == "Farm").Output,
            (await world.State()).PlacedObjects.Single(item => item.Location == "Farm").ReadyAt));

        // A bee house may stand indoors but makes nothing there.
        await world.StandAt("FarmHouse", 5, 5);
        Assert.Null(await world.Place("big_craftable_10", "FarmHouse", 5, 6));
        Assert.Equal(long.MaxValue, (await world.State()).PlacedObjects.Single(item => item.Location == "FarmHouse").ReadyAt);
    }

    [Fact]
    public async Task DailyMachinesFillOvernight()
    {
        using var world = await Start("statues");
        int[] machines = [117, 127, 128, 160, 246, 280];
        for (int i = 0; i < machines.Length; i++) await world.Machine(machines[i], x: 40 + i);
        // Spring 3 to spring 4, Kent's birthday: the Statue of Endless Fortune gives what he loves most.
        await world.Edit((state, _) => state.GameDay = 3);
        await world.Advance(4);
        var placed = (await world.State()).PlacedObjects.ToDictionary(item => GameStateEndpoints.MachineIndex(item.ItemId));
        Assert.Equal("object_167", placed[117].Output);
        Assert.Equal(ObjectItemIds.ForIndex(NpcGiftTastes.BirthdayFavourite(4)), placed[127].Output);
        Assert.Contains(placed[128].Output, new[] { "object_404", "object_420", "object_257", "object_281", "object_422" });
        Assert.Equal("object_386", placed[160].Output);
        Assert.InRange(placed[160].OutputCount, 2, 8);
        Assert.Equal(("coffee", At(4, 360)), (placed[246].Output, placed[246].ReadyAt));
        Assert.Equal(("object_74", At(4, 370)), (placed[280].Output, placed[280].ReadyAt));
        await world.Advance(5);
        var fortune = (await world.State()).PlacedObjects.Single(item => item.ItemId == "big_craftable_127");
        Assert.Contains(fortune.Output, new[] { "object_72", "object_337", "object_749", "object_336" });
    }

    [Fact]
    public async Task ABatteryChargedOvernightIsReadyLaterThanOneChargedByDay()
    {
        using var world = await Start("nightstrike");
        var rod = await world.Machine(MachineRules.LightningRod);
        int day = (await world.State()).GameDay;
        PlacedObject charged = null!;
        for (int tries = 0; tries < 60; tries++)
        {
            await world.Edit((_, progress) => progress.WeatherOverrides[day] = DailyEvents.FarmWeather.Storm);
            // In bed at 6:00: no strike by day, one roll an hour for the rest of it (Utility.overnightLightning).
            await world.Advance(++day, bedTime: 600);
            charged = await world.Placed(rod);
            if (charged.Output != null) break;
        }
        // CalculateMinutesUntilMorning(600) = 1200 + 400 minutes from the new morning on.
        Assert.Equal(("object_787", At(day + 1, 360)), (charged.Output, charged.ReadyAt));
    }

    // ── Placing and taking away ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task ToolsTakeAMachineOffWhateverItIsDoing()
    {
        using var world = await Start("hammer");
        int day = (await world.State()).GameDay;
        await world.Bag();
        // Work in progress is lost...
        var keg = await world.Machine(MachineRules.Keg, "object_346", At(day + 1, 600));
        await world.Ok("pickup", keg);
        Assert.Equal((1, 0), (await world.Held("big_craftable_12"), await world.Held("object_346")));
        // ...a finished product comes along...
        var statue = await world.Machine(MachineRules.StatueOfPerfection, "object_386", 1, count: 5);
        await world.Ok("pickup", statue);
        Assert.Equal((1, 5), (await world.Held("big_craftable_160"), await world.Held("object_386")));
        // ...and what does not fit lies on the ground.
        var loom = await world.Machine(MachineRules.Loom, "object_428", 1);
        await world.Edit((state, _) => state.BagSize = 12);
        await world.Bag(Enumerable.Range(0, 12).Select(i => ("object_" + (16 + i * 2), 1)).ToArray());
        await world.Ok("pickup", loom);
        var state = await world.State();
        Assert.Empty(state.PlacedObjects);
        Assert.Equal(["big_craftable_17", "object_428"], state.FruitTreeDrops.Select(drop => drop.ItemId).Order());
    }

    [Fact]
    public async Task ObjectsStandInTheGreenhouseAndSprinklersWaterThere()
    {
        using var world = await Start("glasshouse");
        await world.Bag(("object_621", 1), ("big_craftable_12", 1));
        int soilX = GreenhouseSoil.ToStoredX(9), soilY = GreenhouseSoil.ToStoredY(12);
        await world.Edit((_, progress) => progress.FarmSoil[1] = new FarmSoilTile(soilX, soilY));
        await world.StandAt("Greenhouse", 8, 12);
        Assert.NotNull(await world.Place("big_craftable_12", "Greenhouse", 9, 13)); // hoed soil
        Assert.Null(await world.Place("object_621", "Greenhouse", 8, 13));
        int day = (await world.State()).GameDay;
        await world.Advance(day + 1);
        await world.Edit((_, progress) => Assert.Equal(day + 1, progress.FarmSoil.Values.Single().WateredDay));
    }

    [Fact]
    public async Task TheHoeDoesNotTillUnderAnObject()
    {
        using var world = await Start("hoeunder");
        await world.Machine(MachineRules.Keg, x: 42);
        await world.StandAt("Farm", 41, 20);
        using var till = await world.Client.PostAsJsonAsync("/api/game/farm/soil", new FarmSoilRequest(Guid.NewGuid(), 42, 19, false));
        Assert.False(till.IsSuccessStatusCode);
        Assert.Contains("có đồ vật", System.Text.RegularExpressions.Regex.Unescape(await till.Content.ReadAsStringAsync()));
        await world.Edit((_, progress) => Assert.Empty(progress.FarmSoil));
    }

    [Fact]
    public async Task ABombDestroysMachinesWithoutGivingThemBack()
    {
        Assert.Equal(GameStateEndpoints.BlastTiles(3).Count, GameStateEndpoints.BlastTiles(3).Distinct().Count());
        Assert.Contains((0, 0), GameStateEndpoints.BlastTiles(3));
        Assert.Contains((3, 0), GameStateEndpoints.BlastTiles(3));
        Assert.DoesNotContain((3, 3), GameStateEndpoints.BlastTiles(3));

        using var world = await Start("bomber");
        await world.Machine(MachineRules.Keg, "object_346", 1, x: 42);
        var far = await world.Machine(MachineRules.Keg, x: 50);
        await world.Bag(("object_286", 1));
        await world.StandAt("Farm", 40, 19);
        using var thrown = await world.Client.PostAsJsonAsync("/api/game/objects/bomb",
            new ObjectActionRequest(Guid.NewGuid(), null, "object_286", 600, "Farm", 41, 20));
        Assert.True(thrown.IsSuccessStatusCode, await thrown.Content.ReadAsStringAsync());
        var state = await world.State();
        Assert.Equal(far, state.PlacedObjects.Single().Id);
        Assert.Empty(state.Inventory);
        Assert.Empty(state.FruitTreeDrops);
    }
}
