using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

[Collection("Database")]
public sealed class MillJunimoTests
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

        public async Task Crops(Action<GameDb> change)
        {
            using var scope = Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            change(db);
            await db.SaveChangesAsync();
        }

        public async Task<GameSnapshot> State() => (await Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;

        public async Task Move(string location, float x, float y) =>
            (await Client.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(x, y, 0, 1, location)))
                .EnsureSuccessStatusCode();

        public async Task Advance(int day) =>
            (await Client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day)))
                .EnsureSuccessStatusCode();
    }

    private static async Task<World> Start(string name, params (string Id, int Amount)[] items)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-mill-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "mill.db"),
            "MillJunimoTestsSecret_2026_LongEnoughToSign");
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
            FarmSiteHelper.ClearMapDebris(progress, 35, 15, 25, 15);
            state.BagSize = 36;
            state.Money = 50_000;
            state.InventoryJson = JsonSerializer.Serialize(items.Select((item, slot) =>
                new StackEntry { Slot = slot, ItemId = item.Id, Amount = item.Amount }).ToList());
        });
        return world;
    }

    [Fact]
    public async Task RobinBuildsAMillThatMillsWheatBeetsAndRiceOvernight()
    {
        using var world = await Start("miller", ("wood", 150), ("stone", 125), ("object_428", 4),
            ("object_262", 5), ("object_284", 2), ("object_271", 3), ("object_24", 1));
        await world.Move("ScienceHouse", 8.5f, -19.5f);
        using (var order = await world.Client.PostAsJsonAsync("/api/game/ranch/build",
                   new RanchBuildRequest(Guid.NewGuid(), "Mill", 1, null, 50, 17)))
            Assert.True(order.IsSuccessStatusCode, await order.Content.ReadAsStringAsync());
        // Robin is busy for two days; the Well comes after.
        using (var busy = await world.Client.PostAsJsonAsync("/api/game/ranch/build",
                   new RanchBuildRequest(Guid.NewGuid(), "Well", 1, null, 40, 17)))
            Assert.Equal(HttpStatusCode.BadRequest, busy.StatusCode);
        // The Junimo Hut is the Wizard's, not Robin's.
        using (var hut = await world.Client.PostAsJsonAsync("/api/game/ranch/build",
                   new RanchBuildRequest(Guid.NewGuid(), "JunimoHut", 1, null, 40, 25)))
            Assert.Equal(HttpStatusCode.BadRequest, hut.StatusCode);
        var ordered = await world.State();
        Assert.Equal(47_500, ordered.Money);
        Assert.DoesNotContain(ordered.Inventory, s => s.ItemId is "wood" or "object_428");
        Assert.Equal(75, ordered.Inventory.Single(s => s.ItemId == "stone").Amount);
        string millId = Assert.Single(ordered.RanchHomes).Id.ToString();

        await world.Move("Farm", 51.5f, -18.5f);
        using (var early = await Load(world, millId, 3, "object_262"))
            Assert.Equal(HttpStatusCode.BadRequest, early.StatusCode);
        await world.Advance(2);
        await world.Advance(3);
        Assert.Equal(1, (await world.State()).RanchHomes.Single().Level);

        await world.Move("Farm", 20.5f, -40.5f);
        using (var far = await Load(world, millId, 3, "object_262"))
            Assert.Equal(HttpStatusCode.BadRequest, far.StatusCode);
        await world.Move("Farm", 51.5f, -18.5f);
        using (var parsnip = await Load(world, millId, 6, "object_24"))
            Assert.Equal(HttpStatusCode.BadRequest, parsnip.StatusCode);
        for (int slot = 3; slot <= 5; slot++)
        {
            string item = new[] { "object_262", "object_284", "object_271" }[slot - 3];
            using var loaded = await Load(world, millId, slot, item);
            Assert.True(loaded.IsSuccessStatusCode, await loaded.Content.ReadAsStringAsync());
        }
        var loadedState = await world.State();
        Assert.DoesNotContain(loadedState.Inventory, s => s.ItemId is "object_262" or "object_284" or "object_271");

        await world.Advance(4);
        var milled = await world.State();
        var output = milled.Chests.Single(c => c.Id.ToString() == millId);
        Assert.Equal("Mill", output.Location);
        Assert.Equal(5, output.Slots.Single(s => s.ItemId == "object_246").Amount);
        Assert.Equal(6, output.Slots.Single(s => s.ItemId == "object_245").Amount);
        Assert.Equal(3, output.Slots.Single(s => s.ItemId == "object_423").Amount);

        // Items left in the output box keep the Mill standing.
        await world.Move("ScienceHouse", 8.5f, -19.5f);
        using (var demolish = await world.Client.PostAsJsonAsync("/api/game/ranch/demolish",
                   new RanchDemolishRequest(Guid.NewGuid(), millId)))
            Assert.Equal(HttpStatusCode.BadRequest, demolish.StatusCode);
        // The output box only opens at the Mill, not from Robin's counter.
        using (var away = await world.Client.PostAsJsonAsync("/api/game/chests/quick-move",
                   new ChestQuickMoveRequest(Guid.NewGuid(), millId, true, output.Slots[0].Slot, 0)))
            Assert.Equal(HttpStatusCode.BadRequest, away.StatusCode);
        await world.Move("Farm", 51.5f, -18.5f);
        foreach (var slot in output.Slots.Select(s => s.Slot).ToArray())
            (await world.Client.PostAsJsonAsync("/api/game/chests/quick-move",
                new ChestQuickMoveRequest(Guid.NewGuid(), millId, true, slot, 0))).EnsureSuccessStatusCode();
        await world.Move("ScienceHouse", 8.5f, -19.5f);
        using (var demolish = await world.Client.PostAsJsonAsync("/api/game/ranch/demolish",
                   new RanchDemolishRequest(Guid.NewGuid(), millId)))
            Assert.True(demolish.IsSuccessStatusCode, await demolish.Content.ReadAsStringAsync());
        var after = await world.State();
        Assert.Empty(after.RanchHomes);
        Assert.DoesNotContain(after.Chests, c => c.Id.ToString() == millId);
        Assert.Equal(5, after.Inventory.Single(s => s.ItemId == "object_246").Amount);
    }

    private static Task<HttpResponseMessage> Load(World world, string millId, int slot, string itemId) =>
        world.Client.PostAsJsonAsync("/api/game/mill/load", new MillLoadRequest(Guid.NewGuid(), millId, slot, itemId));

    private static FarmCropState Parsnip(Guid user, int x, int y) => new()
    {
        UserId = user, TileX = x, TileY = y, SeedItemId = "seeds_parsnip", HarvestItemId = "parsnip",
        ReadyGameDay = 1, DaysToGrow = 4, GrowthDays = 4, ReadyUtc = DateTime.UtcNow
    };

    [Fact]
    public async Task JunimosCarryReadyCropsNearTheHutIntoItsChest()
    {
        using var world = await Start("junimo");
        var hutId = Guid.NewGuid();
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(new RanchBuilding(hutId, "JunimoHut", 50, 17, 0, 1, 1));
            foreach (var (x, y) in new[] { (51, 20), (52, 25), (45, 18), (70, 20) })
                progress.FarmSoil[y * 513 + x] = new FarmSoilTile(x, y, 0, null);
        });
        await world.Crops(db =>
        {
            // Map rows are farm API rows + 1: the hut's door is map (51, 18); radius 8.
            db.FarmCropStates.Add(Parsnip(world.UserId, 51, 20));
            db.FarmCropStates.Add(Parsnip(world.UserId, 52, 25));
            db.FarmCropStates.Add(Parsnip(world.UserId, 45, 18));
            db.FarmCropStates.Add(Parsnip(world.UserId, 70, 20)); // too far
        });
        await world.Crops(db =>
        {
            var unripe = db.FarmCropStates.Single(c => c.UserId == world.UserId && c.TileX == 45);
            unripe.GrowthDays = 2;
        });

        // Nobody on the farm: the Junimos stay home.
        await world.Move("Town", 10.5f, -10.5f);
        using (var away = await Harvest(world, hutId))
            Assert.Equal(HttpStatusCode.BadRequest, away.StatusCode);

        await world.Move("Farm", 60.5f, -30.5f);
        using (var trip = await Harvest(world, hutId))
            Assert.True(trip.IsSuccessStatusCode, await trip.Content.ReadAsStringAsync());
        var state = await world.State();
        var chest = state.Chests.Single(c => c.Id == hutId);
        Assert.Equal("JunimoHut", chest.Location);
        Assert.Equal(2, chest.Slots.Where(s => s.ItemId.StartsWith("parsnip")).Sum(s => s.Amount));
        await world.Crops(db =>
        {
            var left = db.FarmCropStates.Where(c => c.UserId == world.UserId).Select(c => c.TileX).ToList();
            Assert.Equal(new[] { 45, 70 }, left.Order().ToArray());
        });
        // The harvested tiles stay tilled.
        await world.Edit((_, progress) => Assert.True(progress.FarmSoil.ContainsKey(20 * 513 + 51)));
        // The farmer gets no experience from the Junimos' work.
        Assert.Equal(0, state.SkillExperience[0]);

        // A Junimo sent to one tile harvests only that crop, and never one out of the hut's reach.
        await world.Crops(db => db.FarmCropStates.Single(c => c.UserId == world.UserId && c.TileX == 45).GrowthDays = 4);
        using (var far = await world.Client.PostAsJsonAsync("/api/game/junimo/harvest",
                   new JunimoHarvestRequest(Guid.NewGuid(), hutId.ToString(), 70, 20)))
            Assert.True(far.IsSuccessStatusCode);
        await world.Crops(db => Assert.Equal(2, db.FarmCropStates.Count(c => c.UserId == world.UserId)));
        using (var near = await world.Client.PostAsJsonAsync("/api/game/junimo/harvest",
                   new JunimoHarvestRequest(Guid.NewGuid(), hutId.ToString(), 45, 18)))
            Assert.True(near.IsSuccessStatusCode);
        await world.Crops(db => Assert.Equal(70, db.FarmCropStates.Single(c => c.UserId == world.UserId).TileX));
        Assert.Equal(3, (await world.State()).Chests.Single(c => c.Id == hutId).Slots
            .Where(s => s.ItemId.StartsWith("parsnip")).Sum(s => s.Amount));
    }

    [Fact]
    public async Task JunimosStayInTheirHutOnRainyAndWinterDays()
    {
        using var world = await Start("junimorain");
        var hutId = Guid.NewGuid();
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(new RanchBuilding(hutId, "JunimoHut", 50, 17, 0, 1, 1));
            progress.WeatherOverrides[1] = 1;
        });
        await world.Crops(db => db.FarmCropStates.Add(Parsnip(world.UserId, 51, 20)));
        await world.Move("Farm", 51.5f, -20.5f);
        using (var rain = await Harvest(world, hutId))
            Assert.Equal(HttpStatusCode.BadRequest, rain.StatusCode);

        await world.Edit((state, progress) =>
        {
            progress.WeatherOverrides.Clear();
            state.GameDay = 3 * 28 + 5;
        });
        using (var winter = await Harvest(world, hutId))
            Assert.Equal(HttpStatusCode.BadRequest, winter.StatusCode);
        Assert.DoesNotContain((await world.State()).Chests, c => c.Id == hutId && c.Slots.Count > 0);

        // Opening the hut's door makes its chest.
        await world.Edit((state, _) => state.GameDay = 5);
        using (var open = await world.Client.PostAsJsonAsync("/api/game/buildings/chest",
                   new FarmBuildingRequest(Guid.NewGuid(), hutId.ToString())))
            Assert.True(open.IsSuccessStatusCode, await open.Content.ReadAsStringAsync());
        Assert.Contains((await world.State()).Chests, c => c.Id == hutId && c.Location == "JunimoHut");
    }

    [Fact]
    public async Task TheHutsToggleStopsTheJunimosHarvesting()
    {
        using var world = await Start("junimotoggle");
        var hutId = Guid.NewGuid();
        await world.Edit((_, progress) => progress.RanchHomes.Add(new RanchBuilding(hutId, "JunimoHut", 50, 17, 0, 1, 1)));
        await world.Crops(db => db.FarmCropStates.Add(Parsnip(world.UserId, 51, 20)));
        await world.Move("Farm", 51.5f, -20.5f);
        using (var toggle = await Toggle())
            Assert.True(toggle.IsSuccessStatusCode, await toggle.Content.ReadAsStringAsync());
        Assert.True((await world.State()).RanchHomes.Single().NoHarvest);
        (await Harvest(world, hutId)).EnsureSuccessStatusCode();
        await world.Crops(db => Assert.Single(db.FarmCropStates.Where(c => c.UserId == world.UserId)));

        (await Toggle()).EnsureSuccessStatusCode();
        Assert.False((await world.State()).RanchHomes.Single().NoHarvest);
        (await Harvest(world, hutId)).EnsureSuccessStatusCode();
        await world.Crops(db => Assert.Empty(db.FarmCropStates.Where(c => c.UserId == world.UserId)));

        // Far from the hut the button does nothing.
        await world.Move("Farm", 10.5f, -50.5f);
        using (var far = await Toggle())
            Assert.Equal(HttpStatusCode.BadRequest, far.StatusCode);

        Task<HttpResponseMessage> Toggle() => world.Client.PostAsJsonAsync("/api/game/junimo/toggle",
            new FarmBuildingRequest(Guid.NewGuid(), hutId.ToString()));
    }

    private static Task<HttpResponseMessage> Harvest(World world, Guid hutId) =>
        world.Client.PostAsJsonAsync("/api/game/junimo/harvest", new JunimoHarvestRequest(Guid.NewGuid(), hutId.ToString()));
}
