using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Parity module 4, farm animals (FarmAnimals.cs against FarmAnimal / AnimalQueryMenu / tools).</summary>
[Collection("Database")]
public sealed class AnimalParityTests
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

        /// <summary>Stands on map tile (x, y) of a location.</summary>
        public async Task MoveTo(string location, int x, int y) =>
            (await Client.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(x + 0.5f, 0.5f - y, 0, 1, location)))
                .EnsureSuccessStatusCode();

        public async Task Advance()
        {
            int day = (await State()).GameDay;
            (await Client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day + 1)))
                .EnsureSuccessStatusCode();
        }

        public Task<HttpResponseMessage> Post<T>(string path, T body) => Client.PostAsJsonAsync(path, body);
    }

    private static async Task<World> Start(string name, params (string Id, int Amount)[] items)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-animal-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "animal.db"),
            "AnimalParityTestsSecret_2026_LongEnoughToSign");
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

    private static RanchAnimalRequest Animal(Guid id) => new(Guid.NewGuid(), id.ToString());

    [Fact]
    public async Task PettingAndMilkingGiveFarmingExperienceAndMilkingAddsFriendship()
    {
        using var world = await Start("milker", ("tool_MilkPail", 1));
        var barn = Home("Barn", 1);
        Guid cow = Guid.NewGuid();
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(barn);
            progress.RanchAnimals.Add(new RanchAnimal(cow, "cow", "Barn", "Sữa", 0, barn.Id, Age: 9, Friendship: 100, Produce: "object_184"));
        });
        await world.MoveTo(Room("Barn", 1, barn.Id), 5, 6);
        // FarmAnimal.pet: +15 friendship, makeSound and 5 Farming experience.
        await Ok(await world.Post("/api/game/ranch/pet", Animal(cow)));
        var state = await world.State();
        Assert.Equal(5, state.SkillExperience[0]);
        Assert.Equal(115, state.RanchAnimals.Single().Friendship);
        // MilkPail.DoFunction: the milk, +5 friendship and 5 more Farming experience.
        await Ok(await world.Post("/api/game/ranch/harvest", Animal(cow)));
        state = await world.State();
        Assert.Equal(10, state.SkillExperience[0]);
        Assert.Equal(120, state.RanchAnimals.Single().Friendship);
        Assert.Null(state.RanchAnimals.Single().Produce);
        Assert.Contains(state.Inventory, s => s.ItemId == "object_184");
        await Refused(await world.Post("/api/game/ranch/harvest", Animal(cow)));
    }

    [Fact]
    public async Task GrazingEatsTheFarmGrassAndMakesTheAnimalHappy()
    {
        using var world = await Start("grazer");
        var coop = Home("Coop", 1);
        var barn = Home("Barn", 1, 30, 40);
        Guid hen = Guid.NewGuid(), cow = Guid.NewGuid();
        await world.Edit((state, progress) =>
        {
            state.GameDay = 5;
            progress.WeatherOverrides[5] = DailyEvents.FarmWeather.Clear;
            progress.RanchHomes.Add(coop with { AnimalDoorOpen = true });
            progress.RanchHomes.Add(barn with { AnimalDoorOpen = true });
            progress.RanchAnimals.Add(new RanchAnimal(hen, "chicken", "Coop", "Gà", 0, coop.Id, Age: 9, Friendship: 10, Happiness: 40));
            progress.RanchAnimals.Add(new RanchAnimal(cow, "cow", "Barn", "Bò", 0, barn.Id, Age: 9, Friendship: 10, Happiness: 40));
            progress.FarmDebris.RemoveAll(d => d.X is 20 or 21 && d.Y == 60);
            progress.FarmDebris.Add(new FarmDebrisState { X = 20, Y = 60, Kind = "grass", Stage = 4 });
            progress.FarmDebris.Add(new FarmDebrisState { X = 21, Y = 60, Kind = "grass", Stage = 4 });
        });
        // The client sends the vegetation row, one above the FarmDebris map row.
        await Ok(await world.Post("/api/game/ranch/graze", new RanchFieldRequest(Guid.NewGuid(), hen.ToString(), 20, 59)));
        await Ok(await world.Post("/api/game/ranch/graze", new RanchFieldRequest(Guid.NewGuid(), cow.ToString(), 21, 59)));
        var state = await world.State();
        // FarmAnimal.Eat: Grass.reduceBy 2 blades for a coop animal, 4 for a barn animal (the tuft goes).
        Assert.Equal(2, state.FarmDebris.Single(d => d.X == 20 && d.Y == 60).Stage);
        Assert.DoesNotContain(state.FarmDebris, d => d.X == 21 && d.Y == 60);
        Assert.All(state.RanchAnimals, animal =>
        {
            Assert.True(animal.Grazed);
            Assert.Equal(255, animal.Happiness);
            Assert.Equal(18, animal.Friendship);
        });
    }

    [Fact]
    public async Task HayAddsTwiceTheDrainAndAFestivalNightCountsAsFed()
    {
        using var world = await Start("festival");
        var coop = Home("Coop", 1);
        var bare = Home("Coop", 1, 30, 40);
        await world.Edit((state, progress) =>
        {
            state.GameDay = 12;
            progress.RanchHomes.Add(coop with { Hay = [0] });
            progress.RanchHomes.Add(bare);
            progress.RanchAnimals.Add(new RanchAnimal(Guid.NewGuid(), "chicken", "Coop", "No", 0, coop.Id, Age: 9, Happiness: 100, Petted: true));
            progress.RanchAnimals.Add(new RanchAnimal(Guid.NewGuid(), "chicken", "Coop", "Doi", 0, bare.Id, Age: 9, Happiness: 100, Friendship: 100, Petted: true));
        });
        await world.Advance();
        var animals = (await world.State()).RanchAnimals;
        // dayUpdate: fed -> happiness += happinessDrain * 2 (chicken 7); hungry -> -100 happiness, -20 friendship, mood 4.
        var fed = animals.Single(a => a.Name == "No");
        Assert.Equal(114, fed.Happiness);
        Assert.False(fed.Hungry);
        Assert.Equal(2, fed.Mood);
        var hungry = animals.Single(a => a.Name == "Doi");
        Assert.True(hungry.Hungry);
        Assert.Equal(0, hungry.Happiness);
        Assert.Equal(80, hungry.Friendship);
        Assert.Equal(4, hungry.Mood);
        Assert.Equal(10, hungry.DaysOwned);

        // Spring 13 is the Egg Festival: dayUpdate leaves fullness at 250, so no hay is needed tonight.
        await world.Edit((_, progress) =>
        {
            for (int i = 0; i < progress.RanchAnimals.Count; i++)
                progress.RanchAnimals[i] = progress.RanchAnimals[i] with { Petted = true, Happiness = 100 };
        });
        await world.Advance();
        Assert.All((await world.State()).RanchAnimals, animal =>
        {
            Assert.False(animal.Hungry);
            Assert.Equal(114, animal.Happiness);
        });
    }

    [Fact]
    public async Task MilkLeftInTheCowIsReplacedByTheNightsRoll()
    {
        using var world = await Start("overwrite");
        var barn = Home("Barn", 1);
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(barn with { Hay = [0, 1] });
            // Under 200 friendship a cow never gives Large Milk, so the iridium Large Milk must go.
            progress.RanchAnimals.Add(new RanchAnimal(Guid.NewGuid(), "cow", "Barn", "Bò", 0, barn.Id, Age: 9,
                Happiness: 255, Petted: true, DaysSinceLay: 3, Produce: "object_186@4"));
            progress.RanchAnimals.Add(new RanchAnimal(Guid.NewGuid(), "cow", "Barn", "Bê", 0, barn.Id, Age: 1,
                Happiness: 255, Petted: true, DaysSinceLay: 3, Produce: "object_184"));
        });
        await world.Advance();
        var animals = (await world.State()).RanchAnimals;
        Assert.StartsWith("object_184", animals.Single(a => a.Name == "Bò").Produce);
        Assert.Equal(0, animals.Single(a => a.Name == "Bò").DaysSinceLay);
        // A baby's roll is nothing (harvestType 1 sets currentProduce to it).
        Assert.Null(animals.Single(a => a.Name == "Bê").Produce);
    }

    [Fact]
    public async Task SheepRegrowWoolEveryTwoDaysOnlyWhenPettedAtFullHearts()
    {
        using var world = await Start("sheep");
        var barn = Home("Barn", 3);
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(barn with { Hay = [0, 1] });
            progress.RanchAnimals.Add(new RanchAnimal(Guid.NewGuid(), "sheep", "Barn", "Vuốt", 0, barn.Id, Age: 9,
                Friendship: 950, Happiness: 255, Petted: true, DaysSinceLay: 1));
            progress.RanchAnimals.Add(new RanchAnimal(Guid.NewGuid(), "sheep", "Barn", "Bỏ", 0, barn.Id, Age: 9,
                Friendship: 950, Happiness: 255, DaysSinceLay: 1));
        });
        await world.Advance();
        var animals = (await world.State()).RanchAnimals;
        // FarmAnimal.pet sets daysToLay 2 for a sheep at 900 friendship; unpetted it stays 3.
        Assert.NotNull(animals.Single(a => a.Name == "Vuốt").Produce);
        Assert.Null(animals.Single(a => a.Name == "Bỏ").Produce);
        Assert.Equal(2, animals.Single(a => a.Name == "Bỏ").DaysSinceLay);
    }

    [Fact]
    public async Task PigsDigOnlyWithTheirTruffleAndItIsForagedOnPickup()
    {
        using var world = await Start("truffle");
        var barn = Home("Barn", 3, 30, 40);
        Guid pig = Guid.NewGuid(), lazy = Guid.NewGuid();
        await world.Edit((state, progress) =>
        {
            state.GameDay = 5;
            progress.WeatherOverrides[5] = DailyEvents.FarmWeather.Clear;
            progress.RanchHomes.Add(barn with { AnimalDoorOpen = true });
            progress.RanchAnimals.Add(new RanchAnimal(pig, "pig", "Barn", "Heo", 0, barn.Id, Age: 20, Produce: "object_430"));
            progress.RanchAnimals.Add(new RanchAnimal(lazy, "pig", "Barn", "Lười", 0, barn.Id, Age: 20));
        });
        // FarmAnimal.behaviors: no currentProduce, no digging.
        await Refused(await world.Post("/api/game/ranch/dig", new RanchFieldRequest(Guid.NewGuid(), lazy.ToString(), 36, 47)));
        await Ok(await world.Post("/api/game/ranch/dig", new RanchFieldRequest(Guid.NewGuid(), pig.ToString(), 36, 47)));
        var state = await world.State();
        // findTruffle: at 0 friendship the roll (<= friendship / 1500) never lets it dig again.
        Assert.Null(state.RanchAnimals.Single(a => a.Id == pig).Produce);
        await Refused(await world.Post("/api/game/ranch/dig", new RanchFieldRequest(Guid.NewGuid(), pig.ToString(), 37, 47)));
        var truffle = state.RanchProducts.Single(p => p.Location == "Farm");

        // Picked up like forage: Foraging 7 experience; Botanist makes it iridium.
        await world.Edit((_, progress) => progress.Professions.Add(16));
        await world.MoveTo("Farm", truffle.X, truffle.Y);
        await Ok(await world.Post("/api/game/ranch/collect", new RanchProductRequest(Guid.NewGuid(), truffle.Id.ToString())));
        state = await world.State();
        Assert.Contains(state.Inventory, s => s.ItemId == "object_430@4");
        Assert.Equal(7, state.SkillExperience[2]);
        Assert.Equal(0, state.SkillExperience[0]);
    }

    [Fact]
    public async Task AnEggOffTheCoopFloorGivesFiveFarming()
    {
        using var world = await Start("eggs");
        var coop = Home("Coop", 1);
        Guid egg = Guid.NewGuid();
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(coop);
            progress.RanchProducts.Add(new RanchProduct(egg, "object_176@2", coop.Id.ToString(), 3, 5));
        });
        await world.MoveTo(Room("Coop", 1, coop.Id), 3, 6);
        await Ok(await world.Post("/api/game/ranch/collect", new RanchProductRequest(Guid.NewGuid(), egg.ToString())));
        var state = await world.State();
        Assert.Contains(state.Inventory, s => s.ItemId == "object_176@2");
        Assert.Equal(5, state.SkillExperience[0]);
        Assert.Equal(0, state.SkillExperience[2]);
    }

    [Fact]
    public async Task SellingPaysByFriendshipAndOnlyBarnAnimalsCanBreed()
    {
        using var world = await Start("seller");
        var coop = Home("Coop", 1);
        var barn = Home("Barn", 2, 30, 40);
        Guid hen = Guid.NewGuid(), cow = Guid.NewGuid();
        await world.Edit((state, progress) =>
        {
            state.Money = 1000;
            progress.RanchHomes.Add(coop);
            progress.RanchHomes.Add(barn);
            progress.RanchAnimals.Add(new RanchAnimal(hen, "chicken", "Coop", "Gà", 0, coop.Id, Age: 9, Friendship: 500));
            progress.RanchAnimals.Add(new RanchAnimal(cow, "cow", "Barn", "Bò", 0, barn.Id, Age: 9, Friendship: 1000));
        });
        await world.MoveTo("Farm", 20, 20);
        await Refused(await world.Post("/api/game/ranch/breed", Animal(hen)));
        await Ok(await world.Post("/api/game/ranch/breed", Animal(cow)));
        Assert.False((await world.State()).RanchAnimals.Single(a => a.Id == cow).AllowReproduction);
        // FarmAnimal.getSellPrice: 800 * (500 / 1000 + 0.3) = 640.
        await Ok(await world.Post("/api/game/ranch/sell", Animal(hen)));
        var state = await world.State();
        Assert.Equal(1640, state.Money);
        Assert.DoesNotContain(state.RanchAnimals, a => a.Id == hen);
    }

    [Fact]
    public async Task ANewbornIsNamedIntoItsParentsBarn()
    {
        using var world = await Start("birth");
        var barn = Home("Barn", 2);
        Guid cow = Guid.NewGuid();
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(barn);
            progress.RanchAnimals.Add(new RanchAnimal(cow, "cow", "Barn", "Mẹ", 1, barn.Id, Age: 9));
            progress.RanchAnimals.Add(new RanchAnimal(Guid.NewGuid(), "goat", "Barn", "Dê", 0, barn.Id, Age: 9));
            progress.PendingBirth = new RanchBirth(cow, barn.Id, 1);
        });
        Assert.Equal(cow, (await world.State()).PendingBirth!.Parent);
        await Refused(await world.Post("/api/game/ranch/birth", new RanchBirthRequest(Guid.NewGuid(), "dê")));
        await Ok(await world.Post("/api/game/ranch/birth", new RanchBirthRequest(Guid.NewGuid(), "Bê")));
        var state = await world.State();
        Assert.Null(state.PendingBirth);
        var baby = state.RanchAnimals.Single(a => a.Name == "Bê");
        Assert.Equal("cow", baby.Species);
        Assert.Equal(1, baby.Variant);
        Assert.Equal(cow, baby.Parent);
        Assert.Equal(0, baby.Age);
        await Refused(await world.Post("/api/game/ranch/birth", new RanchBirthRequest(Guid.NewGuid(), "Khác")));
    }

    [Fact]
    public async Task BlueChickensNeedShanesEvent()
    {
        using var world = await Start("blue");
        var coop = Home("Coop", 3);
        await world.Edit((state, progress) =>
        {
            state.Money = 100000;
            progress.RanchHomes.Add(coop);
        });
        await world.MoveTo("AnimalShop", 12, 16);
        for (int i = 0; i < 6; i++)
            await Ok(await world.Post("/api/game/ranch/buy", new RanchBuyRequest(Guid.NewGuid(), "chicken", "Gà" + i, coop.Id.ToString())));
        var chickens = (await world.State()).RanchAnimals;
        Assert.Equal(6, chickens.Count());
        Assert.All(chickens, chicken => Assert.InRange(chicken.Variant, 0, 1));
    }

    /// <summary>getPurchaseAnimalStock asks for the building once; PurchaseAnimalsMenu then takes any barn with room.</summary>
    [Fact]
    public async Task ABoughtAnimalMayLiveInASmallerBarn()
    {
        using var world = await Start("smaller");
        var small = Home("Barn", 1);
        var coop = Home("Coop", 3);
        var big = Home("Barn", 2);
        await world.Edit((state, progress) =>
        {
            state.Money = 100000;
            progress.RanchHomes.Add(small);
            progress.RanchHomes.Add(coop);
        });
        await world.MoveTo("AnimalShop", 12, 16);
        Task<HttpResponseMessage> Buy(string name, Guid home) =>
            world.Post("/api/game/ranch/buy", new RanchBuyRequest(Guid.NewGuid(), "goat", name, home.ToString()));
        await Refused(await Buy("Dê", small.Id));
        await world.Edit((_, progress) => progress.RanchHomes.Add(big));
        await Refused(await Buy("Dê", coop.Id));
        for (int i = 0; i < 4; i++) await Ok(await Buy("Dê" + i, small.Id));
        await Refused(await Buy("Dê", small.Id));
        await Ok(await Buy("Dê", big.Id));
        var state = await world.State();
        Assert.Equal(5, state.RanchAnimals.Count());
        Assert.Equal(100000 - 5 * 4000, state.Money);
    }

    [Fact]
    public async Task RenamingTakesAFreeNameAndKeepsTheOldOneOtherwise()
    {
        using var world = await Start("rename");
        var coop = Home("Coop", 1);
        Guid hen = Guid.NewGuid();
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(coop);
            progress.RanchAnimals.Add(new RanchAnimal(hen, "chicken", "Coop", "Mơ", 0, coop.Id, Age: 9));
            progress.RanchAnimals.Add(new RanchAnimal(Guid.NewGuid(), "chicken", "Coop", "Mận", 0, coop.Id, Age: 9));
        });
        await world.MoveTo(Room("Coop", 1, coop.Id), 4, 6);
        // Utility.areThereAnyOtherAnimalsWithThisName: a name another animal has is not taken; empty neither.
        await Refused(await world.Post("/api/game/ranch/rename", new RanchRenameRequest(Guid.NewGuid(), hen.ToString(), "Mận")));
        await Refused(await world.Post("/api/game/ranch/rename", new RanchRenameRequest(Guid.NewGuid(), hen.ToString(), "  ")));
        await Refused(await world.Post("/api/game/ranch/rename", new RanchRenameRequest(Guid.NewGuid(), hen.ToString(), new string('a', 19))));
        Assert.Equal("Mơ", (await world.State()).RanchAnimals.Single(a => a.Id == hen).Name);
        // Its own name in another case is fine.
        await Ok(await world.Post("/api/game/ranch/rename", new RanchRenameRequest(Guid.NewGuid(), hen.ToString(), " Đào ")));
        Assert.Equal("Đào", (await world.State()).RanchAnimals.Single(a => a.Id == hen).Name);
        await Ok(await world.Post("/api/game/ranch/rename", new RanchRenameRequest(Guid.NewGuid(), hen.ToString(), "đào")));
        Assert.Equal("đào", (await world.State()).RanchAnimals.Single(a => a.Id == hen).Name);
        // Away from the animal (another map): refused.
        await world.MoveTo("Town", 10, 10);
        await Refused(await world.Post("/api/game/ranch/rename", new RanchRenameRequest(Guid.NewGuid(), hen.ToString(), "Xa")));
    }

    [Fact]
    public async Task MovingHomeNeedsTheSameBuildingTypeWithRoom()
    {
        using var world = await Start("rehome");
        var coop = Home("Coop", 3);
        var smallCoop = Home("Coop", 1, 30, 40);
        var barn = Home("Barn", 1, 50, 40);
        Guid rabbit = Guid.NewGuid();
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(coop);
            progress.RanchHomes.Add(smallCoop);
            progress.RanchHomes.Add(barn);
            progress.RanchAnimals.Add(new RanchAnimal(rabbit, "rabbit", "Coop", "Thỏ", 0, coop.Id, Age: 9));
            for (int i = 0; i < 4; i++)
                progress.RanchAnimals.Add(new RanchAnimal(Guid.NewGuid(), "chicken", "Coop", "Gà" + i, 0, smallCoop.Id, Age: 9));
            progress.RanchProducts.Add(new RanchProduct(Guid.NewGuid(), "object_440", coop.Id.ToString(), 3, 5));
        });
        await world.MoveTo(Room("Coop", 3, coop.Id), 4, 6);
        async Task<string> Move(Guid building)
        {
            using var response = await world.Post("/api/game/ranch/rehome", new RanchRehomeRequest(Guid.NewGuid(), rabbit.ToString(), building.ToString()));
            return response.IsSuccessStatusCode ? "" : await response.Content.ReadAsStringAsync();
        }
        // CantLiveThere, BuildingFull, AlreadyHome, in that order.
        Assert.Contains("không sống được ở đây", await Move(barn.Id));
        Assert.Contains("đã đầy", await Move(smallCoop.Id));
        Assert.Contains("đã là nhà", await Move(coop.Id));
        // buildingType.Contains(buildingTypeILiveIn): any coop, whatever its level, once there is room.
        await world.Edit((_, progress) => progress.RanchAnimals.RemoveAll(a => a.Name == "Gà0"));
        Assert.Equal("", await Move(smallCoop.Id));
        var state = await world.State();
        Assert.Equal(smallCoop.Id, state.RanchAnimals.Single(a => a.Id == rabbit).Home);
        // What it laid stays in the old coop.
        Assert.Contains(state.RanchProducts, p => p.Location == coop.Id.ToString());
    }
}
