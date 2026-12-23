using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// The land areas a farmer owns besides the starter farm: unlocking them, working only one's own ground, buildings that
/// stay inside the fence, and what each kind of land gives.
/// </summary>
[Collection("Database")]
public sealed class LandAreaTests
{
    private sealed class World : IDisposable
    {
        public required string Directory;
        public required WebApplicationFactory<Program> Factory;
        public required HttpClient Client;
        public required Guid UserId;

        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
            try { System.IO.Directory.Delete(Directory, true); } catch (IOException) { }
        }

        public async Task Edit(Action<GameDb, PlayerState, PlayerProgress> change)
        {
            using var scope = Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            var state = await db.PlayerStates.SingleAsync(s => s.UserId == UserId);
            var progress = PlayerProgress.FromJson(state.ProgressJson);
            change(db, state, progress);
            state.ProgressJson = JsonSerializer.Serialize(progress);
            await db.SaveChangesAsync();
        }

        /// <summary>Gives the farmer a lot in a slot, as the auction or the fee would.</summary>
        public Task Give(string parcel, int slot) => Edit((db, _, _) => db.TvLandHoldings.Add(new TvLandHolding
            { Id = Guid.NewGuid(), OwnerId = UserId, ParcelId = parcel, Name = parcel, IsPermanent = true, Slot = slot }));

        public async Task<GameSnapshot> State() => (await Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
        public async Task<TvLandResponse> Land() => (await Client.GetFromJsonAsync<TvLandResponse>("/api/tv/land"))!;
        public async Task<FarmCropListResponse> Crops() => (await Client.GetFromJsonAsync<FarmCropListResponse>("/api/game/farm/crops"))!;

        /// <summary>A spring day without rain or a festival, nor a festival the day after; <paramref name="rainAfter"/>: it may rain then.</summary>
        public async Task<int> DryDay(bool rainAfter)
        {
            for (int day = 3; day < 28; day++)
            {
                if (GameStateEndpoints.ConstructionReadyDay(day - 1, 1) != day || GameStateEndpoints.ConstructionReadyDay(day, 1) != day + 1) continue;
                await Edit((_, state, _) => state.GameDay = day);
                var weather = (await State()).Weather!;
                if (!DailyEvents.FarmWeather.IsRain(weather.Today) && (rainAfter || !DailyEvents.FarmWeather.IsRain(weather.Tomorrow))) return day;
            }
            throw new InvalidOperationException("It rained all spring.");
        }

        /// <summary>Stands on a map tile.</summary>
        public async Task Stand(string location, int x, int y) =>
            (await Client.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(x + 0.5f, 0.5f - y, 0, 1, location)))
                .EnsureSuccessStatusCode();
        public async Task AtRobin() => (await Client.PostAsJsonAsync("/api/world/presence/sync",
            new WorldPlayerSyncRequest(8.5f, -19.5f, 0, 1, "ScienceHouse"))).EnsureSuccessStatusCode();

        public Task<HttpResponseMessage> Unlock(string lot, Guid? id = null) =>
            Client.PostAsJsonAsync("/api/tv/land/unlock", new TvUnlockRequest(id ?? Guid.NewGuid(), lot));
        // Soil is stored one row above the map's.
        public Task<HttpResponseMessage> Till(int slot, int x, int y) => Client.PostAsJsonAsync("/api/game/farm/soil",
            new FarmSoilRequest(Guid.NewGuid(), x + LandSlots.OffsetX(slot), y - 1 + LandSlots.OffsetY(slot), false));
        public Task<HttpResponseMessage> Build(string kind, int slot, int x, int y) => Client.PostAsJsonAsync("/api/game/ranch/build",
            new RanchBuildRequest(Guid.NewGuid(), kind, 1, "", x + LandSlots.OffsetX(slot), y + LandSlots.OffsetY(slot)));
        public Task<HttpResponseMessage> MoveTo(Guid id, int slot, int x, int y) => Client.PostAsJsonAsync("/api/game/ranch/move",
            new RanchMoveRequest(Guid.NewGuid(), id.ToString(), x + LandSlots.OffsetX(slot), y + LandSlots.OffsetY(slot)));
        public Task<HttpResponseMessage> Place(string item, string location, int x, int y) =>
            Client.PostAsJsonAsync("/api/game/objects/place", new PlaceObjectRequest(Guid.NewGuid(), item, location, x, y));
        public async Task Advance(int day) =>
            await Ok(await Client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day)));
    }

    private static async Task<World> Start(string name, long money, params (string Id, int Amount)[] items)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-land-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "land.db"), "LandAreaTestsSecret_2026_LongEnoughToSign!");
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
        await world.Edit((_, state, _) =>
        {
            state.BagSize = 36;
            state.Money = money;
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
            string body = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, response.StatusCode + body);
            if (because != null) Assert.Contains(because, body);
        }
    }

    [Fact]
    public void EveryLotHasGroundAGateAndItsOwnRange()
    {
        foreach (var lot in LandCatalog.Table.Lots)
        {
            Assert.True(LandCatalog.SoilTiles(lot) >= 60, lot.Id);
            int bottom = lot.Y + lot.Height - 1;
            int gate = Enumerable.Range(lot.X, lot.Width).Single(x => LandCatalog.GroundAt(lot, x, bottom) == LandCatalog.Gate);
            Assert.Equal(LandCatalog.Gate, LandCatalog.GroundAt(lot, gate, bottom - 1));
            Assert.Equal(LandCatalog.Blocked, LandCatalog.GroundAt(lot, lot.X - 1, lot.Y));
            Assert.Equal(LandCatalog.Blocked, LandCatalog.GroundAt(lot, lot.X, lot.Y + lot.Height));
        }
        // Prices of the small lots only go up.
        Assert.Equal(LandCatalog.SmallLots.Select(lot => lot.Price).Order(), LandCatalog.SmallLots.Select(lot => lot.Price));

        var seen = new HashSet<(int, int)>();
        for (int slot = 1; slot <= LandSlots.Count; slot++)
            foreach (var (x, y) in new[] { (0, 0), (LandSlots.Width - 1, LandSlots.Height - 1) })
            {
                int storedX = x + LandSlots.OffsetX(slot), storedY = y + LandSlots.OffsetY(slot);
                Assert.Equal(slot, LandSlots.SlotAt(storedX, storedY));
                Assert.False(GreenhouseSoil.IsStored(storedX, storedY));
                Assert.InRange(storedX, 0, 512);
                Assert.InRange(storedY, 0, 512);
                Assert.True(seen.Add((storedX, storedY)));
            }
        Assert.Equal(0, LandSlots.SlotAt(79, 64));
        Assert.Equal(0, LandSlots.SlotOf("Land_11"));
        Assert.Equal(0, LandSlots.SlotOf("Land_01"));
        Assert.Equal(10, LandSlots.SlotOf("Land_10"));
    }

    [Fact]
    public async Task TheLimitCountsTheStarterFarmAndDebtStopsNewLand()
    {
        using var world = await Start("landlimit", 1_000_000);
        await world.Edit((_, state, _) => state.RentDebt = 100);
        await Refused(await world.Unlock("small-001"), "hóa đơn");
        await world.Edit((_, state, _) => state.RentDebt = 0);

        // Two clicks at once: one lot, one fee.
        var both = await Task.WhenAll(world.Unlock("small-001"), world.Unlock("small-001"));
        Assert.Single(both, response => response.IsSuccessStatusCode);
        foreach (var response in both) response.Dispose();
        Assert.Equal(998_000, (await world.Land()).Money);

        for (int i = 1; i <= 8; i++) await world.Give($"auction-{i:000}", i + 1);
        var land = await world.Land();
        Assert.Equal(land.MaxAreas, land.AreasHeld);
        await Refused(await world.Unlock("small-002"), "tối đa 10");
        Assert.Equal(998_000, (await world.Land()).Money);
        Assert.Equal(Enumerable.Range(1, 9).Select(LandSlots.Location), (await world.State()).LandAreas.Select(area => area.Location));
    }

    [Fact]
    public async Task OnlyOwnedGroundInsideTheFenceIsWorked()
    {
        using var world = await Start("landowner", 10_000, ("seeds_parsnip", 20), ("hoe", 1), ("watering_can", 1));
        // Not bought yet: standing there and hoeing gets nothing.
        await world.Stand("Land_1", 8, 13);
        await Refused(await world.Till(1, 8, 13), "chưa sở hữu");

        await Ok(await world.Unlock("small-001")); // x 5-16, y 10-19
        await world.Stand("Land_1", 8, 13);
        await Ok(await world.Till(1, 8, 13));
        await world.Stand("Land_1", 5, 10);
        await Refused(await world.Till(1, 4, 10));   // the fence
        await Refused(await world.Till(1, 5, 9));
        await Ok(await world.Till(1, 5, 10));        // the lot's own corner
        await world.Stand("Land_1", 11, 18);
        await Refused(await world.Till(1, 11, 18));  // the way in
        // Someone else's slot.
        await world.Stand("Land_2", 8, 13);
        await Refused(await world.Till(2, 8, 13), "chưa sở hữu");

        // Standing on the starter farm does not reach the area, nor the other way round.
        await world.Stand("Farm", 8, 14);
        await Refused(await world.Till(1, 8, 14));
        await world.Stand("Land_1", 8, 14);
        await Refused(await world.Till(0, 8, 14));

        var soil = (await world.Crops()).Soil;
        Assert.Contains(soil, tile => tile.TileX == 8 + LandSlots.OffsetX(1) && tile.TileY == 12 + LandSlots.OffsetY(1));
        Assert.Equal(2, soil.Length);
    }

    [Fact]
    public async Task AnAreaIsUsedWholeWhateverTheStarterFarmOwes()
    {
        using var world = await Start("landwhole", 10_000, ("seeds_parsnip", 20), ("hoe", 1));
        await Ok(await world.Unlock("small-001"));
        await world.Edit((_, state, progress) =>
        {
            state.RentDebt = 300;
            for (int i = 0; i < 30; i++) progress.FarmSoil[40 * 513 + i] = new FarmSoilTile(i, 40);
        });
        await world.Stand("Farm", 5, 41);
        await Refused(await world.Till(0, 5, 42));
        await world.Stand("Land_1", 8, 13);
        await Ok(await world.Till(1, 8, 13));
        await Ok(await world.Client.PostAsJsonAsync("/api/game/farm/plant", new PlantFarmCropRequest(Guid.NewGuid(),
            8 + LandSlots.OffsetX(1), 12 + LandSlots.OffsetY(1), 0, "seeds_parsnip")));
        // The area's tiles do not count toward the starter farm's limit.
        Assert.Equal(30, (await world.Land()).FarmTilesUsed);
        await world.Edit((db, _, _) => db.FarmCropStates.Single().IsWatered = true);
        await world.Advance(2);
        Assert.Equal(1, Assert.Single((await world.Crops()).Crops).GrowthDays);
    }

    [Fact]
    public async Task ABarnStaysInsideTheFenceAndMayMoveBetweenAreas()
    {
        using var world = await Start("landbuilder", 200_000, ("wood", 999), ("stone", 999));
        await Ok(await world.Unlock("small-001")); // x 5-16, y 10-19; the way in at x 11, y 18-19
        await world.Give("auction-001", 2);        // x 71-91, y 23-33
        await world.AtRobin();
        await Ok(await world.Build("Coop", 1, 9, 10));
        var coop = Assert.Single((await world.State()).RanchHomes);
        Assert.Equal(("Land_1", 9, 10), (coop.Location, coop.X, coop.Y));

        // Robin is done: moving is allowed again.
        await world.Edit((_, _, progress) => progress.RanchHomes[0] = progress.RanchHomes[0] with { Level = 1, ReadyDay = 0 });
        await world.AtRobin();
        await Refused(await world.MoveTo(coop.Id, 1, 4, 10));    // over the left fence
        await Refused(await world.MoveTo(coop.Id, 1, 9, 9));    // over the top
        await Refused(await world.MoveTo(coop.Id, 1, 5, 17));   // its doorstep would be outside
        await Refused(await world.MoveTo(coop.Id, 1, 9, 16));    // on the way in
        await Refused(await world.MoveTo(coop.Id, 3, 9, 10), "chưa sở hữu");
        await Ok(await world.MoveTo(coop.Id, 2, 75, 25));
        coop = Assert.Single((await world.State()).RanchHomes);
        Assert.Equal(("Land_2", 75, 25), (coop.Location, coop.X, coop.Y));

        // A crop is in the way, and special buildings belong on the starter farm.
        await world.Stand("Land_1", 13, 12);
        await Ok(await world.Till(1, 13, 12));
        await world.Edit((db, _, _) => db.FarmCropStates.Add(new FarmCropState { UserId = world.UserId, TileX = 13 + LandSlots.OffsetX(1),
            TileY = 11 + LandSlots.OffsetY(1), SeedItemId = "seeds_parsnip", HarvestItemId = "parsnip", ReadyGameDay = 5, DaysToGrow = 4, ReadyUtc = DateTime.UtcNow }));
        await world.AtRobin();
        await Refused(await world.MoveTo(coop.Id, 1, 9, 10), "cây trồng");
        await Refused(await world.Build("Mill", 1, 6, 11), "nông trại chính");
    }

    [Fact]
    public async Task ObjectsStandOnOwnedGroundAndSprinklersWaterTheAreasSoil()
    {
        using var world = await Start("landobjects", 10_000, ("object_599", 3));
        await world.Stand("Land_1", 8, 13);
        await Refused(await world.Place("object_599", "Land_1", 8, 13));
        await Ok(await world.Unlock("small-001"));
        await Ok(await world.Till(1, 9, 13));
        await Refused(await world.Place("object_599", "Land_1", 9, 13));  // on tilled soil
        await Ok(await world.Place("object_599", "Land_1", 8, 13));
        await world.Stand("Land_1", 5, 13);
        await Refused(await world.Place("object_599", "Land_1", 4, 13));  // the fence
        await world.Advance(2);
        Assert.True(Assert.Single((await world.Crops()).Soil).IsWatered);
    }

    [Fact]
    public async Task MeadowFeedsAnimalsLetOutOnADryDay()
    {
        using var world = await Start("landmeadow", 10_000);
        await world.Give("auction-001", 1); // a meadow
        await world.Give("auction-003", 2); // plain land
        Guid meadow = Guid.NewGuid(), plain = Guid.NewGuid(), happy = Guid.NewGuid(), hungry = Guid.NewGuid();
        int day = await world.DryDay(rainAfter: true);
        await world.Edit((_, state, progress) =>
        {
            state.GameDay = day;
            progress.RanchHomes.Add(new RanchBuilding(meadow, "Coop", 75 + LandSlots.OffsetX(1), 25 + LandSlots.OffsetY(1), 1, 1, 0, AnimalDoorOpen: true));
            progress.RanchHomes.Add(new RanchBuilding(plain, "Coop", 10 + LandSlots.OffsetX(2), 48 + LandSlots.OffsetY(2), 1, 1, 0, AnimalDoorOpen: true));
            progress.RanchAnimals.Add(new RanchAnimal(happy, "chicken", "Coop", "No", 0, meadow, Age: 10));
            progress.RanchAnimals.Add(new RanchAnimal(hungry, "chicken", "Coop", "Doi", 0, plain, Age: 10));
        });
        await world.Advance(day + 1);
        var animals = (await world.State()).RanchAnimals;
        Assert.False(animals.Single(animal => animal.Id == happy).Hungry);
        Assert.True(animals.Single(animal => animal.Id == hungry).Hungry);
    }

    [Fact]
    public async Task FertileAndRichSoilGiveMoreAndWaterLastsNearTheLake()
    {
        using var world = await Start("landtraits", 10_000);
        await world.Give("auction-008", 1); // very fertile, rich soil; x 5-32, y 37-59
        await world.Give("auction-002", 2); // near water; x 30-55, y 38-53
        await world.Give("auction-003", 3); // no water; x 4-31, y 44-59
        int dry = await world.DryDay(rainAfter: false);
        await world.Edit((_, state, progress) =>
        {
            state.GameDay = dry;
            foreach (int slot in new[] { 2, 3 })
                for (int i = 0; i < 100; i++)
                {
                    int x = 32 + i % 20, y = 46 + i / 20;
                    if (slot == 3) x -= 26;
                    x += LandSlots.OffsetX(slot);
                    y += LandSlots.OffsetY(slot);
                    progress.FarmSoil[y * 513 + x] = new FarmSoilTile(x, y, dry);
                }
        });
        await world.Advance(dry + 1);
        var soil = (await world.Crops()).Soil;
        Assert.InRange(soil.Count(tile => tile.IsWatered && LandSlots.SlotAt(tile.TileX, tile.TileY) == 2), 25, 75);
        Assert.Equal(0, soil.Count(tile => tile.IsWatered && LandSlots.SlotAt(tile.TileX, tile.TileY) == 3));

        // 60 ripe parsnips: 15% give one more.
        await world.Edit((db, state, _) =>
        {
            state.InventoryJson = "[]";
            for (int i = 0; i < 60; i++)
                db.FarmCropStates.Add(new FarmCropState { UserId = world.UserId, TileX = 8 + i % 12 + LandSlots.OffsetX(1), TileY = 41 + i / 12 + LandSlots.OffsetY(1),
                    SeedItemId = "seeds_parsnip", HarvestItemId = "parsnip", ReadyGameDay = 1, DaysToGrow = 4, GrowthDays = 4, ReadyUtc = DateTime.UtcNow });
        });
        for (int i = 0; i < 60; i++)
        {
            int x = 8 + i % 12, row = 41 + i / 12;
            if (i % 3 == 0) await world.Stand("Land_1", x, row + 1);
            await Ok(await world.Client.PostAsJsonAsync("/api/game/farm/harvest",
                new HarvestFarmCropRequest(Guid.NewGuid(), x + LandSlots.OffsetX(1), row + LandSlots.OffsetY(1))));
        }
        int got = (await world.State()).Inventory.Where(stack => stack.ItemId.StartsWith("parsnip")).Sum(stack => stack.Amount);
        Assert.InRange(got, 61, 85);
    }

    [Fact]
    public async Task LotsWonBeforeTheAreasExistedGetASlotOnStartup()
    {
        using var world = await Start("landveteran", 500);
        await world.Edit((db, _, _) =>
        {
            foreach (string parcel in new[] { "auction-004", "auction-009" })
                db.TvLandHoldings.Add(new TvLandHolding { Id = Guid.NewGuid(), OwnerId = world.UserId, ParcelId = parcel, Name = parcel, IsPermanent = true });
        });
        Assert.Empty((await world.State()).LandAreas);
        using (var scope = world.Factory.Services.CreateScope())
            await TvEconomyEndpoints.EnsureTables(scope.ServiceProvider.GetRequiredService<GameDb>());
        var areas = (await world.State()).LandAreas;
        Assert.Equal(new[] { 1, 2 }, areas.Select(area => area.Slot));
        // The ninth parcel is a further lot like the first.
        Assert.Equal("auction-001", areas.Single(area => area.Name.EndsWith(" 2")).LotId);
    }
}
