using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Incubators, Auto-Grabber, Heater, Auto-Petter, Feed Hopper and animal machines (CoopBarnEquipment.cs).</summary>
[Collection("Database")]
public sealed class CoopBarnEquipmentTests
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

        public async Task<GameSnapshot> State() => (await Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;

        public async Task Move(string location, float x, float y) =>
            (await Client.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(x, y, 0, 1, location)))
                .EnsureSuccessStatusCode();

        /// <summary>Stands on map tile (x, y) of a location.</summary>
        public Task MoveTo(string location, int x, int y) => Move(location, x + 0.5f, 0.5f - y);

        public async Task Advance(int bedTime = 0)
        {
            int day = (await State()).GameDay;
            (await Client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day + 1, BedTime: bedTime)))
                .EnsureSuccessStatusCode();
        }

        public Task<HttpResponseMessage> Post<T>(string path, T body) => Client.PostAsJsonAsync(path, body);
    }

    private static async Task<World> Start(string name, params (string Id, int Amount)[] items)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-coop-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "coop.db"),
            "CoopBarnEquipmentTestsSecret_2026_LongEnoughToSign");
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
        await world.Edit((state, _) =>
        {
            state.BagSize = 36;
            state.InventoryJson = JsonSerializer.Serialize(items.Select((item, slot) =>
                new StackEntry { Slot = slot, ItemId = item.Id, Amount = item.Amount }).ToList());
        });
        return world;
    }

    private static async Task Ok(HttpResponseMessage response)
    {
        using (response) Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task Refused(HttpResponseMessage response)
    {
        using (response) Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static string Room(string kind, int level, Guid id) => kind + (level > 1 ? level.ToString() : "") + "_" + id;

    private static RanchBuilding Home(string kind, int level, int x = 10, int y = 40) =>
        new(Guid.NewGuid(), kind, x, y, level, level, 1);

    [Fact]
    public async Task BigCoopIncubatorHatchesANamedChickAfter9000Minutes()
    {
        using var world = await Start("hatcher", ("object_176", 2), ("object_305", 1), ("object_388", 1));
        var coop = Home("Coop", 1);
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(coop with { TargetLevel = 2, ReadyDay = 2 });
            progress.RanchAnimals.AddRange(Enumerable.Range(0, 7).Select(i =>
                new RanchAnimal(Guid.NewGuid(), "chicken", "Coop", "Gà" + i, 0, coop.Id, Age: 5)));
        });
        // Coop.upgrade: the morning the Big Coop is finished it has an incubator on tile (2, 3).
        await world.Advance();
        string room = Room("Coop", 2, coop.Id);
        var incubator = (await world.State()).PlacedObjects.Single(p => p.ItemId == "big_craftable_101");
        Assert.Equal((room, 2, 3), (incubator.Location, incubator.X, incubator.Y));

        await world.MoveTo(room, 2, 4);
        await Refused(await world.Post("/api/game/ranch/incubate", new IncubateRequest(Guid.NewGuid(), incubator.Id.ToString(), "object_388", 600)));
        await Ok(await world.Post("/api/game/ranch/incubate", new IncubateRequest(Guid.NewGuid(), incubator.Id.ToString(), "object_176", 600)));
        await Refused(await world.Post("/api/game/ranch/incubate", new IncubateRequest(Guid.NewGuid(), incubator.Id.ToString(), "object_305", 610)));
        var loaded = (await world.State()).PlacedObjects.Single(p => p.Id == incubator.Id);
        Assert.Equal("object_176", loaded.Variant);
        // 9000 minutes from 10:00 are five machine days of 1600 minutes and end in the night after the sixth.
        Assert.Equal(8L * 1440 + 360, loaded.ReadyAt);
        Assert.Equal(1, (await world.State()).Inventory.Single(s => s.ItemId == "object_176").Amount);
        // It is the coop's own: tools do not take it off.
        await Refused(await world.Post("/api/game/objects/pickup", new ObjectActionRequest(Guid.NewGuid(), incubator.Id.ToString(), null, 600)));

        await Refused(await world.Post("/api/game/ranch/hatch", new HatchRequest(Guid.NewGuid(), incubator.Id.ToString(), "Bông", 1600)));
        for (int day = 0; day < 7; day++) await world.Advance();
        await world.MoveTo(room, 2, 4);
        await Refused(await world.Post("/api/game/ranch/hatch", new HatchRequest(Guid.NewGuid(), incubator.Id.ToString(), "Gà0", 600)));
        await Ok(await world.Post("/api/game/ranch/hatch", new HatchRequest(Guid.NewGuid(), incubator.Id.ToString(), "Bông", 600)));
        var state = await world.State();
        var chick = state.RanchAnimals.Single(a => a.Name == "Bông");
        Assert.Equal(("chicken", coop.Id, 0), (chick.Species, chick.Home, chick.Age));
        Assert.Null(state.PlacedObjects.Single(p => p.Id == incubator.Id).Variant);

        // AnimalHouse_Incubator_HouseFull: with 8 of 8 animals the next egg waits.
        await Ok(await world.Post("/api/game/ranch/incubate", new IncubateRequest(Guid.NewGuid(), incubator.Id.ToString(), "object_305", 600)));
        await world.Edit((_, progress) =>
        {
            int i = progress.PlacedObjects.FindIndex(p => p.Id == incubator.Id);
            progress.PlacedObjects[i] = progress.PlacedObjects[i] with { ReadyAt = 0 };
        });
        await Refused(await world.Post("/api/game/ranch/hatch", new HatchRequest(Guid.NewGuid(), incubator.Id.ToString(), "Hư", 600)));
        await world.Edit((_, progress) => progress.RanchAnimals.RemoveAll(a => a.Name == "Gà0"));
        await Ok(await world.Post("/api/game/ranch/hatch", new HatchRequest(Guid.NewGuid(), incubator.Id.ToString(), "Hư", 600)));
        Assert.Equal("void_chicken", (await world.State()).RanchAnimals.Single(a => a.Name == "Hư").Species);
    }

    [Fact]
    public async Task CoopmasterHalvesIncubationAndOstrichEggsNeedTheBarnIncubator()
    {
        using var world = await Start("ostrich", ("object_107", 1), ("object_289", 2), ("big_craftable_254", 1));
        var coop = Home("Coop", 2);
        var barn = Home("Barn", 1, 30, 40);
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(coop);
            progress.RanchHomes.Add(barn);
            progress.Professions.Add(0);
            progress.Professions.Add(2);
        });
        await world.Advance();
        string coopRoom = Room("Coop", 2, coop.Id), barnRoom = Room("Barn", 1, barn.Id);
        var incubator = (await world.State()).PlacedObjects.Single(p => p.ItemId == "big_craftable_101");
        await world.MoveTo(coopRoom, 2, 4);
        // The regular incubator takes no Ostrich Egg; the Ostrich Incubator is for barns.
        await Refused(await world.Post("/api/game/ranch/incubate", new IncubateRequest(Guid.NewGuid(), incubator.Id.ToString(), "object_289", 600)));
        await Refused(await world.Post("/api/game/objects/place", new PlaceObjectRequest(Guid.NewGuid(), "big_craftable_254", coopRoom, 5, 5)));
        // A Dinosaur Egg takes 18000 minutes, halved for a Coopmaster.
        await Ok(await world.Post("/api/game/ranch/incubate", new IncubateRequest(Guid.NewGuid(), incubator.Id.ToString(), "object_107", 600)));
        // 9000 minutes from 10:00 are five machine days of 1600 minutes and end in the night after the sixth.
        Assert.Equal(8L * 1440 + 360, (await world.State()).PlacedObjects.Single(p => p.Id == incubator.Id).ReadyAt);

        await world.MoveTo(barnRoom, 8, 6);
        await Ok(await world.Post("/api/game/objects/place", new PlaceObjectRequest(Guid.NewGuid(), "big_craftable_254", barnRoom, 8, 5)));
        var ostrichIncubator = (await world.State()).PlacedObjects.Single(p => p.ItemId == "big_craftable_254");
        await Ok(await world.Post("/api/game/ranch/incubate", new IncubateRequest(Guid.NewGuid(), ostrichIncubator.Id.ToString(), "object_289", 600)));
        Assert.Equal(7L * 1440 + 360, (await world.State()).PlacedObjects.Single(p => p.Id == ostrichIncubator.Id).ReadyAt);
        await world.Edit((_, progress) =>
        {
            int i = progress.PlacedObjects.FindIndex(p => p.Id == ostrichIncubator.Id);
            progress.PlacedObjects[i] = progress.PlacedObjects[i] with { ReadyAt = 0 };
        });
        await Ok(await world.Post("/api/game/ranch/hatch", new HatchRequest(Guid.NewGuid(), ostrichIncubator.Id.ToString(), "Đà", 600)));
        var ostrich = (await world.State()).RanchAnimals.Single(a => a.Name == "Đà");
        Assert.Equal(("ostrich", barn.Id), (ostrich.Species, ostrich.Home));

        // Taking the Ostrich Incubator off with an egg inside gives the egg back too.
        await Ok(await world.Post("/api/game/ranch/incubate", new IncubateRequest(Guid.NewGuid(), ostrichIncubator.Id.ToString(), "object_289", 600)));
        await Ok(await world.Post("/api/game/objects/pickup", new ObjectActionRequest(Guid.NewGuid(), ostrichIncubator.Id.ToString(), null, 600)));
        var bag = (await world.State()).Inventory;
        Assert.Equal(1, bag.Single(s => s.ItemId == "object_289").Amount);
        Assert.Equal(1, bag.Single(s => s.ItemId == "big_craftable_254").Amount);
    }

    [Fact]
    public async Task AutoGrabberGathersEggsMilkAndWoolEachMorning()
    {
        using var world = await Start("grabber");
        var coop = Home("Coop", 1);
        var barn = Home("Barn", 3, 30, 40);
        Guid grabberCoop = Guid.NewGuid(), grabberBarn = Guid.NewGuid();
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(coop with { Hay = [0] });
            progress.RanchHomes.Add(barn);
            progress.RanchAnimals.Add(new RanchAnimal(Guid.NewGuid(), "chicken", "Coop", "Gà", 0, coop.Id, Age: 9, Happiness: 255, Petted: true, DaysSinceLay: 5));
            progress.RanchProducts.Add(new RanchProduct(Guid.NewGuid(), "object_176", coop.Id.ToString(), 3, 5));
            progress.RanchProducts.Add(new RanchProduct(Guid.NewGuid(), "object_176", coop.Id.ToString(), 4, 5));
            progress.RanchAnimals.Add(new RanchAnimal(Guid.NewGuid(), "cow", "Barn", "Bò", 0, barn.Id, Age: 9, Produce: "object_184@2"));
            progress.RanchAnimals.Add(new RanchAnimal(Guid.NewGuid(), "sheep", "Barn", "Cừu", 0, barn.Id, Age: 9, Produce: "object_440"));
            progress.PlacedObjects.Add(new PlacedObject(grabberCoop, "big_craftable_165", Room("Coop", 1, coop.Id), 6, 6));
            progress.PlacedObjects.Add(new PlacedObject(grabberBarn, "big_craftable_165", Room("Barn", 3, barn.Id), 4, 6));
        });
        await world.Advance();
        var state = await world.State();
        var coopChest = state.Chests.Single(c => c.Id == grabberCoop);
        Assert.Equal("AutoGrabber", coopChest.Location);
        // Only what the hen laid overnight goes in (FarmAnimal.dayUpdate); eggs already on the floor stay.
        Assert.Equal(1, coopChest.Slots.Where(s => s.ItemId.StartsWith("object_17")).Sum(s => s.Amount));
        Assert.Equal(2, state.RanchProducts.Count(p => p.Location == coop.Id.ToString()));
        var barnChest = state.Chests.Single(c => c.Id == grabberBarn);
        Assert.Contains(barnChest.Slots, s => s.ItemId == "object_184@2");
        Assert.Contains(barnChest.Slots, s => s.ItemId == "object_440");
        Assert.All(state.RanchAnimals, animal => Assert.Null(animal.Produce));

        // A grabber holding items cannot be taken off; emptied through the chest menu it can.
        await world.MoveTo(Room("Coop", 1, coop.Id), 6, 7);
        await Refused(await world.Post("/api/game/objects/pickup", new ObjectActionRequest(Guid.NewGuid(), grabberCoop.ToString(), null, 600)));
        await Ok(await world.Post("/api/game/ranch/grabber", new ObjectActionRequest(Guid.NewGuid(), grabberCoop.ToString(), null, 600)));
        foreach (var slot in coopChest.Slots.Select(s => s.Slot).ToList())
            await Ok(await world.Post("/api/game/chests/quick-move", new ChestQuickMoveRequest(Guid.NewGuid(), grabberCoop.ToString(), true, slot, 0)));
        await Ok(await world.Post("/api/game/objects/pickup", new ObjectActionRequest(Guid.NewGuid(), grabberCoop.ToString(), null, 600)));
        state = await world.State();
        Assert.DoesNotContain(state.Chests, c => c.Id == grabberCoop);
        Assert.Contains(state.Inventory, s => s.ItemId == "big_craftable_165");
    }

    [Fact]
    public async Task HeaterKeepsAnimalsHappyOnWinterNights()
    {
        using var world = await Start("heater");
        var warm = Home("Coop", 1);
        var cold = Home("Coop", 1, 30, 40);
        await world.Edit((state, progress) =>
        {
            state.GameDay = 90; // winter 6
            progress.RanchHomes.Add(warm with { Hay = [0], ReadyDay = 1 });
            progress.RanchHomes.Add(cold with { Hay = [0], ReadyDay = 1 });
            progress.RanchAnimals.Add(new RanchAnimal(Guid.NewGuid(), "chicken", "Coop", "Ấm", 0, warm.Id, Age: 9, Happiness: 200, Petted: true));
            progress.RanchAnimals.Add(new RanchAnimal(Guid.NewGuid(), "chicken", "Coop", "Lạnh", 0, cold.Id, Age: 9, Happiness: 200, Petted: true));
            progress.PlacedObjects.Add(new PlacedObject(Guid.NewGuid(), "big_craftable_104", Room("Coop", 1, warm.Id), 6, 6));
        });
        await world.Advance();
        var animals = (await world.State()).RanchAnimals;
        // Chicken drain 7 per ten minutes from 18:00 while over 150: the cold one 200 -> 144, then +14 for hay.
        Assert.Equal(255, animals.Single(a => a.Name == "Ấm").Happiness);
        Assert.Equal(158, animals.Single(a => a.Name == "Lạnh").Happiness);
        // Bedtime 19:00: only 7 ticks, the cold one stops at 151 and the hay brings it to 165.
        await world.Edit((_, progress) =>
        {
            for (int i = 0; i < progress.RanchAnimals.Count; i++)
                progress.RanchAnimals[i] = progress.RanchAnimals[i] with { Happiness = 200, Petted = true };
            for (int i = 0; i < progress.RanchHomes.Count; i++)
                progress.RanchHomes[i] = progress.RanchHomes[i] with { Hay = [0] };
        });
        await world.Advance(bedTime: 1900);
        Assert.Equal(165, (await world.State()).RanchAnimals.Single(a => a.Name == "Lạnh").Happiness);
    }

    [Fact]
    public async Task AutoPetterPetsAtDawnAndTheFarmerAddsTheRest()
    {
        using var world = await Start("petter");
        var coop = Home("Coop", 1);
        Guid hen = Guid.NewGuid();
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(coop with { Hay = [0] });
            progress.RanchAnimals.Add(new RanchAnimal(hen, "chicken", "Coop", "Mơ", 0, coop.Id, Age: 9, Friendship: 100, Happiness: 100, Petted: true));
            progress.PlacedObjects.Add(new PlacedObject(Guid.NewGuid(), "big_craftable_272", Room("Coop", 1, coop.Id), 6, 6));
        });
        await world.Advance();
        var animal = (await world.State()).RanchAnimals.Single();
        Assert.True(animal.AutoPetted);
        Assert.Equal(108, animal.Friendship);
        await world.MoveTo(Room("Coop", 1, coop.Id), 4, 6);
        await Ok(await world.Post("/api/game/ranch/pet", new RanchAnimalRequest(Guid.NewGuid(), hen.ToString())));
        Assert.Equal(115, (await world.State()).RanchAnimals.Single().Friendship);
        // No hay tonight, but auto-petted animals lose no friendship for a missed petting.
        await world.Edit((_, progress) => progress.RanchAnimals[0] = progress.RanchAnimals[0] with { Petted = false });
        await world.Advance();
        animal = (await world.State()).RanchAnimals.Single();
        Assert.Equal(115 - 20 + 8, animal.Friendship);
    }

    [Fact]
    public async Task HayIntoTheFeedHopperFillsTheSilos()
    {
        using var world = await Start("hopper", ("object_178", 300));
        var coop = Home("Coop", 1);
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(coop);
            progress.RanchHomes.Add(new RanchBuilding(Guid.NewGuid(), "Silo", 30, 40, 1, 1, 1));
            progress.PiecesOfHay = 200;
        });
        await world.MoveTo(Room("Coop", 1, coop.Id), 3, 4);
        await Ok(await world.Post("/api/game/ranch/hopper-fill", new HopperFillRequest(Guid.NewGuid(), coop.Id.ToString(), 300)));
        var state = await world.State();
        Assert.Equal(240, state.PiecesOfHay);
        Assert.Equal(260, state.Inventory.Single(s => s.ItemId == "object_178").Amount);
        await Refused(await world.Post("/api/game/ranch/hopper-fill", new HopperFillRequest(Guid.NewGuid(), coop.Id.ToString(), 260)));
    }

    [Fact]
    public async Task UpgradesCarryEquipmentAndMayonnaiseTakesOstrichEggs()
    {
        using var world = await Start("upgrade", ("object_289@2", 1), ("object_928", 1));
        var coop = Home("Coop", 1);
        Guid heater = Guid.NewGuid(), mayo = Guid.NewGuid();
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(coop with { TargetLevel = 2, ReadyDay = 2 });
            progress.PlacedObjects.Add(new PlacedObject(heater, "big_craftable_104", Room("Coop", 1, coop.Id), 2, 3));
            progress.PlacedObjects.Add(new PlacedObject(mayo, "big_craftable_24", "Farm", 50, 20));
        });
        await world.Advance();
        var placed = (await world.State()).PlacedObjects;
        // Coop.upgrade: what stood on (2, 3) moves to (14, 8) for the incubator.
        var moved = placed.Single(p => p.Id == heater);
        Assert.Equal((Room("Coop", 2, coop.Id), 14, 8), (moved.Location, moved.X, moved.Y));
        Assert.Single(placed, p => p.ItemId == "big_craftable_101" && p.X == 2 && p.Y == 3);

        await world.MoveTo("Farm", 50, 21);
        await Ok(await world.Post("/api/game/objects/load", new ObjectActionRequest(Guid.NewGuid(), mayo.ToString(), "object_289@2", 600)));
        var machine = (await world.State()).PlacedObjects.Single(p => p.Id == mayo);
        Assert.Equal(("object_306@2", 10), (machine.Output, machine.OutputCount));
        await Ok(await world.Post("/api/game/objects/collect", new ObjectActionRequest(Guid.NewGuid(), mayo.ToString(), null, 800)));
        await Ok(await world.Post("/api/game/objects/load", new ObjectActionRequest(Guid.NewGuid(), mayo.ToString(), "object_928", 800)));
        machine = (await world.State()).PlacedObjects.Single(p => p.Id == mayo);
        Assert.Equal(("object_306@2", 3), (machine.Output, machine.OutputCount));
    }
}
