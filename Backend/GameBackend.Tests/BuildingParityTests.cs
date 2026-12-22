using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Robin's carpenter menu and the farm's building rules (CarpenterMenu, BuildableGameLocation,
/// Building.dayUpdate): festival days, a busy Robin, what a site may hold, demolishing without losing
/// anything, sheds and extra shipping bins.
/// </summary>
[Collection("Database")]
public sealed class BuildingParityTests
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

        public async Task<PlayerProgress> Progress()
        {
            using var scope = Factory.Services.CreateScope();
            var state = await scope.ServiceProvider.GetRequiredService<GameDb>().PlayerStates.SingleAsync(s => s.UserId == UserId);
            return PlayerProgress.FromJson(state.ProgressJson);
        }

        public async Task AddCrop(int x, int y)
        {
            using var scope = Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            db.FarmCropStates.Add(new FarmCropState
            {
                UserId = UserId, TileX = x, TileY = y, SeedItemId = "seeds_parsnip", HarvestItemId = "parsnip",
                ReadyGameDay = 5, DaysToGrow = 4, GrowthDays = 0, ReadyUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        public async Task<GameSnapshot> State() => (await Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;

        public async Task Move(string location, float x, float y) =>
            (await Client.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(x, y, 0, 1, location)))
                .EnsureSuccessStatusCode();

        public Task AtRobin() => Move("ScienceHouse", 8.5f, -19.5f);
        public Task AtWizardBook() => Move("WizardHouse", 2.5f, -14f);

        public async Task Advance(int day) =>
            (await Client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day)))
                .EnsureSuccessStatusCode();

        public Task<HttpResponseMessage> Build(string kind, int level, int x, int y, Guid? id = null) =>
            Client.PostAsJsonAsync("/api/game/ranch/build", new RanchBuildRequest(Guid.NewGuid(), kind, level, id?.ToString(), x, y));

        public Task<HttpResponseMessage> MoveBuilding(Guid id, int x, int y) =>
            Client.PostAsJsonAsync("/api/game/ranch/move", new RanchMoveRequest(Guid.NewGuid(), id.ToString(), x, y));

        public Task<HttpResponseMessage> Demolish(Guid id) =>
            Client.PostAsJsonAsync("/api/game/ranch/demolish", new RanchDemolishRequest(Guid.NewGuid(), id.ToString()));
    }

    private static async Task<World> Start(string name, params (string Id, int Amount)[] items)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-build-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "build.db"),
            "BuildingParityTestsSecret_2026_LongEnoughToSign");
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
            FarmSiteHelper.ClearMapDebris(progress, 55, 18, 20, 10);
            progress.FarmDebris.Clear();
            progress.Milestones.Seen.Add("hasPickedUpMagicInk");
            state.BagSize = 36;
            state.Money = 100_000;
            state.InventoryJson = JsonSerializer.Serialize(items.Select((item, slot) =>
                new StackEntry { Slot = slot, ItemId = item.Id, Amount = item.Amount }).ToList());
        });
        return world;
    }

    private static async Task Ok(HttpResponseMessage response)
    {
        using (response) Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task Refused(HttpResponseMessage response, string? because = null)
    {
        using (response)
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            if (because != null) Assert.Contains(because, await response.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public void ConstructionDaysSkipFestivalMornings()
    {
        // Building.dayUpdate: no work on the Egg Festival (spring 13) or the Flower Dance (spring 24).
        Assert.Equal(15, GameStateEndpoints.ConstructionReadyDay(11, 3));
        Assert.Equal(14, GameStateEndpoints.ConstructionReadyDay(12, 1));
        Assert.Equal(4, GameStateEndpoints.ConstructionReadyDay(1, 3));
        Assert.Equal(26, GameStateEndpoints.ConstructionReadyDay(22, 3));
        Assert.Equal(7, GameStateEndpoints.ConstructionReadyDay(7, 0));
    }

    [Fact]
    public async Task RobinWorksAroundFestivalsAndHerShopShutsOnThem()
    {
        using var world = await Start("festivalbuilder", ("wood", 900), ("stone", 500), ("object_388", 450));
        await world.Edit((state, _) => state.GameDay = 11);
        await world.AtRobin();
        await Ok(await world.Build("Coop", 1, 58, 19));
        Assert.Equal(15, (await world.State()).RanchHomes.Single().ReadyDay);

        await world.Edit((state, progress) =>
        {
            state.GameDay = 13;
            progress.RanchHomes.Clear();
        });
        await Refused(await world.Build("Coop", 1, 58, 19), "lễ hội");
        await Refused(await world.Client.PostAsJsonAsync("/api/game/robin/upgrade-house", new BackpackRequest(Guid.NewGuid())), "lễ hội");
        Assert.Equal(96_000, (await world.State()).Money);
    }

    [Fact]
    public async Task RobinsMenuWaitsWhileSheBuildsButTheWizardsBookMovesAnUpgradingBuilding()
    {
        using var world = await Start("busybuilder", ("wood", 900), ("stone", 500));
        var silo = Guid.NewGuid();
        await world.Edit((_, progress) => progress.RanchHomes.Add(new RanchBuilding(silo, "Silo", 66, 20, 1, 1, 0)));
        await world.AtRobin();
        await Ok(await world.Build("Coop", 1, 58, 19));
        var coop = (await world.State()).RanchHomes.Single(home => home.Kind == "Coop").Id;
        await Refused(await world.MoveBuilding(silo, 62, 24), "Robin đang thi công");
        await Refused(await world.Demolish(silo), "Robin đang thi công");

        await world.AtWizardBook();
        await Refused(await world.MoveBuilding(coop, 58, 23), "đang thi công");
        await Ok(await world.MoveBuilding(silo, 62, 24));

        // A built coop being upgraded (daysUntilUpgrade) may still be moved.
        await world.Edit((state, progress) =>
        {
            int index = progress.RanchHomes.FindIndex(home => home.Id == coop);
            progress.RanchHomes[index] = progress.RanchHomes[index] with { Level = 1, TargetLevel = 2, ReadyDay = state.GameDay + 2 };
        });
        await Ok(await world.MoveBuilding(coop, 58, 20));
        Assert.Equal((58, 20), (await world.State()).RanchHomes.Where(home => home.Id == coop).Select(home => (home.X, home.Y)).Single());

        // Without the Magic Ink the book cannot be read.
        await world.Edit((_, progress) => progress.Milestones.Seen.Remove("hasPickedUpMagicInk"));
        await Refused(await world.MoveBuilding(silo, 66, 20), "mực ma thuật");
    }

    [Fact]
    public async Task ASiteMustBeBuildableAndFreeButSoilFloorsAndSeedsAreBuiltOver()
    {
        using var world = await Start("sitebuilder", ("wood", 900), ("stone", 500));
        var well = Guid.NewGuid();
        var coop = Guid.NewGuid();
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(new RanchBuilding(well, "Well", 70, 24, 1, 1, 0));
            progress.RanchHomes.Add(new RanchBuilding(coop, "Coop", 58, 19, 1, 1, 0));
            progress.PlacedObjects.Add(new PlacedObject(Guid.NewGuid(), "big_craftable_599", "Farm", 62, 25));
            progress.FruitTrees.Add(new FruitTreeState("Farm", 66, 26, 628));
            progress.FarmDebris.Add(new FarmDebrisState { X = 64, Y = 23, Kind = "meteorite" });
            progress.FarmPests ??= new();
            progress.FarmPests.GiantCrops.Add(new GiantCropState(Guid.NewGuid(), "cauliflower", 58, 24));
        });
        await world.AddCrop(66, 22);
        await world.AtWizardBook();
        // Bushes, unbuildable map tiles, objects, fruit trees, meteorites, giant crops and crops stop it.
        await Refused(await world.MoveBuilding(well, 34, 11), "Bụi cây");
        await Refused(await world.MoveBuilding(well, 30, 30), "Không thể xây");
        await Refused(await world.MoveBuilding(well, 61, 24), "đồ vật");
        await Refused(await world.MoveBuilding(well, 65, 25), "đồ vật");
        await Refused(await world.MoveBuilding(well, 65, 21), "cỏ dại");
        await Refused(await world.MoveBuilding(well, 58, 25), "đồ vật");
        await Refused(await world.MoveBuilding(well, 66, 21), "đồ vật");
        // A building may stand on another's doorstep (the coop's is (59, 22)) ...
        await Ok(await world.MoveBuilding(well, 58, 22));
        await world.Edit((_, progress) =>
        {
            int index = progress.RanchHomes.FindIndex(home => home.Id == well);
            progress.RanchHomes[index] = progress.RanchHomes[index] with { X = 70, Y = 24 };
        });
        // ... but its own door needs a buildable tile or a path below it.
        await world.Edit((_, progress) => progress.PlacedObjects.Add(new PlacedObject(Guid.NewGuid(), "big_craftable_599", "Farm", 59, 23)));
        await Refused(await world.MoveBuilding(coop, 58, 20), "Lối vào");
        await world.Edit((_, progress) =>
        {
            progress.PlacedObjects.RemoveAll(placed => placed.X == 59 && placed.Y == 23);
            progress.PlacedObjects.Add(new PlacedObject(Guid.NewGuid(), "object_328", "Farm", 59, 23));
        });
        await Ok(await world.MoveBuilding(coop, 58, 20));

        // A new building takes the hoed soil, floors and tree seeds under it; grass too.
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Clear();
            progress.PlacedObjects.Clear();
            progress.FarmDebris.Clear();
            progress.FarmPests!.GiantCrops.Clear();
            progress.FarmSoil[60 + 21 * 513] = new FarmSoilTile(60, 21);
            progress.PlacedObjects.Add(new PlacedObject(Guid.NewGuid(), "object_328", "Farm", 61, 22));
            progress.PlacedObjects.Add(new PlacedObject(Guid.NewGuid(), "object_328", "Farm", 59, 23));
            progress.FarmDebris.Add(new FarmDebrisState { X = 62, Y = 21, Kind = "tree", Index = 1, Stage = 0 });
            progress.FarmDebris.Add(new FarmDebrisState { X = 63, Y = 22, Kind = "grass", Stage = 4 });
        });
        await world.AtRobin();
        await Ok(await world.Build("Coop", 1, 58, 20));
        var progress = await world.Progress();
        Assert.Empty(progress.FarmSoil);
        Assert.Empty(progress.FarmDebris);
        // The floor on the doorstep (59, 23) stays: it is the coop's path.
        Assert.Equal((59, 23), progress.PlacedObjects.Select(placed => (placed.X, placed.Y)).Single());
    }

    [Fact]
    public async Task NothingInsideIsLostWhenABuildingIsDemolished()
    {
        using var world = await Start("demolisher");
        Guid shed = Guid.NewGuid(), coop = Guid.NewGuid(), pond = Guid.NewGuid(), silo = Guid.NewGuid();
        Guid keg = Guid.NewGuid(), egg = Guid.NewGuid();
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(new RanchBuilding(shed, "Shed", 58, 19, 1, 1, 0));
            progress.RanchHomes.Add(new RanchBuilding(coop, "Coop", 58, 23, 2, 2, 0));
            progress.RanchHomes.Add(new RanchBuilding(pond, "FishPond", 66, 19, 1, 1, 0));
            progress.RanchHomes.Add(new RanchBuilding(silo, "Silo", 66, 25, 1, 1, 0));
            progress.PiecesOfHay = 200;
            progress.PlacedObjects.Add(new PlacedObject(keg, "big_craftable_12", "Shed_" + shed, 5, 6));
            progress.PlacedObjects.Add(new PlacedObject(Guid.NewGuid(), "big_craftable_101", "Coop2_" + coop, 2, 3));
            progress.RanchProducts.Add(new RanchProduct(egg, "object_176", coop.ToString(), 4, 5));
            progress.FishPonds = new() { [pond] = new FishPondState { Fish = "fish_142", Population = 1, MaxOccupants = 3 } };
        });
        await world.AtRobin();
        await Refused(await world.Demolish(shed), "lấy hết đồ");
        await Refused(await world.Demolish(coop), "lấy hết đồ");
        await Refused(await world.Demolish(pond), "lấy hết đồ");
        await world.Edit((_, progress) =>
        {
            progress.PlacedObjects.RemoveAll(placed => placed.Id == keg);
            progress.RanchProducts.Clear();
            progress.FishPonds![pond].Population = 0;
        });
        await Ok(await world.Demolish(shed));
        await Ok(await world.Demolish(coop));
        await Ok(await world.Demolish(pond));
        // Farm.piecesOfHay is not cut back when a silo goes.
        await Ok(await world.Demolish(silo));
        var progress = await world.Progress();
        Assert.Empty(progress.RanchHomes);
        Assert.Empty(progress.PlacedObjects);
        Assert.Empty(progress.FishPonds!);
        Assert.Equal(200, progress.PiecesOfHay);
    }

    [Fact]
    public async Task RobinBuildsAShedAndItsUpgradeKeepsWhatIsInside()
    {
        using var world = await Start("shedbuilder", ("wood", 900), ("stone", 500));
        await world.AtRobin();
        await Ok(await world.Build("Shed", 1, 58, 19));
        var ordered = await world.State();
        var shed = ordered.RanchHomes.Single();
        // Blueprint "Shed": 15,000g and 300 wood; 7x3 with the door at (3, 2).
        Assert.Equal(85_000, ordered.Money);
        Assert.Equal(600, ordered.Inventory.Single(s => s.ItemId == "wood").Amount);
        Assert.Equal((7, 3, true, 0), (shed.Width, shed.Height, shed.HasDoor, shed.Capacity));
        for (int day = 2; day <= shed.ReadyDay; day++) await world.Advance(day);
        Assert.Equal(1, (await world.State()).RanchHomes.Single().Level);

        await world.Edit((_, progress) =>
            progress.PlacedObjects.Add(new PlacedObject(Guid.NewGuid(), "big_craftable_12", "Shed_" + shed.Id, 5, 6)));
        await world.AtRobin();
        await Ok(await world.Build("Shed", 2, 0, 0, shed.Id));
        var upgrading = await world.State();
        Assert.Equal(65_000, upgrading.Money);
        int ready = upgrading.RanchHomes.Single().ReadyDay;
        Assert.Equal(upgrading.GameDay + 2, ready);
        for (int day = upgrading.GameDay + 1; day <= ready; day++) await world.Advance(day);
        var progress = await world.Progress();
        Assert.Equal("Shed2_" + shed.Id, progress.PlacedObjects.Single(item => item.ItemId == "big_craftable_12").Location);
    }

    [Fact]
    public async Task AShippingBinStandsAtOnceAndTakesShipments()
    {
        using var world = await Start("binbuilder", ("wood", 200), ("object_24", 5));
        await world.AtRobin();
        await Ok(await world.Build("ShippingBin", 1, 62, 22));
        var state = await world.State();
        var bin = state.RanchHomes.Single();
        // Pre-fabricated: 250g, 150 wood, no construction time.
        Assert.Equal((1, state.GameDay, 99_750), (bin.Level, bin.ReadyDay, state.Money));
        int slot = state.Inventory.Single(s => s.ItemId == "object_24").Slot;

        await world.Move("Farm", 40.5f, -30.5f);
        await Refused(await world.Client.PostAsJsonAsync("/api/game/shipping/deposit", new SellRequest(Guid.NewGuid(), slot, "object_24", 1)));
        await world.Move("Farm", 63f, -21.5f);
        await Ok(await world.Client.PostAsJsonAsync("/api/game/shipping/deposit", new SellRequest(Guid.NewGuid(), slot, "object_24", 1)));
        Assert.Single((await world.State()).Shipping);
    }

    [Fact]
    public async Task AnAutoGrabbersBoxOnlyOpensBesideIt()
    {
        using var world = await Start("grabberreach");
        Guid barn = Guid.NewGuid(), grabber = Guid.NewGuid();
        await world.Edit((state, progress) =>
        {
            progress.RanchHomes.Add(new RanchBuilding(barn, "Barn", 58, 19, 1, 1, 0));
            progress.PlacedObjects.Add(new PlacedObject(grabber, "big_craftable_165", "Barn_" + barn, 10, 6));
            state.ChestsJson = JsonSerializer.Serialize(new List<ChestEntry>
            {
                new() { Id = grabber, Name = "Máy tự gom", Location = "AutoGrabber", TileX = 10, TileY = 6,
                    Slots = [new StackEntry { Slot = 0, ItemId = "object_176", Amount = 1 }] }
            });
        });
        await world.Move("Farm", 60.5f, -23.5f);
        await Refused(await world.Client.PostAsJsonAsync("/api/game/chests/quick-move",
            new ChestQuickMoveRequest(Guid.NewGuid(), grabber.ToString(), true, 0, 0)));
        await world.Move("Barn_" + barn, 10.5f, -5.5f);
        await Ok(await world.Client.PostAsJsonAsync("/api/game/chests/quick-move",
            new ChestQuickMoveRequest(Guid.NewGuid(), grabber.ToString(), true, 0, 0)));
        Assert.Contains((await world.State()).Inventory, s => s.ItemId == "object_176");
    }
}
