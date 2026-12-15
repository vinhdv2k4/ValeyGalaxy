using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Module 5 of the parity audit: Pet.cs, Cat.cs, Dog.cs, the pet event and the bowl.</summary>
[Collection("Database")]
public sealed class PetHorseParityTests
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

        public async Task Advance(int day) =>
            (await Client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day)))
                .EnsureSuccessStatusCode();

        public Task<HttpResponseMessage> Milestone(MilestoneRequest body) => Client.PostAsJsonAsync("/api/game/milestones", body);
    }

    private static async Task<World> Start(string name)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-pet-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "pet.db"),
            "PetHorseParityTestsSecret_2026_LongEnoughToSign");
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
        return new World { Directory = directory, Factory = factory, Client = client, UserId = userId };
    }

    private static async Task Ok(HttpResponseMessage response)
    {
        using (response) Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task Refused(HttpResponseMessage response)
    {
        using (response) Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static MilestoneRequest Adopt(int day, int time, string choice) =>
        new(Guid.NewGuid(), "complete", "pet_adoption", day, time, "Farm", Choice: choice, Name: "Bánh Bao");

    [Fact]
    public async Task MarnieOffersTheCreatedKindAndBreedAndComesAnywayFromDayTwenty()
    {
        using var world = await Start("petfarmer");
        using (var scope = world.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            // CharacterCustomization: a dog (Farmer.catPerson false), breed 2.
            db.Farmers.Add(new FarmerProfile { UserId = world.UserId, Name = "Petfarmer", Pet = 1, PetBreed = 2 });
            await db.SaveChangesAsync();
        }
        await world.Move("Farm", 60.5f, -15.5f);
        // Day 1, nothing earned: the event's own preconditions (1000g) are not met.
        await Refused(await world.Milestone(Adopt(1, 700, "adopt")));
        // GameLocation.checkForEvents: from DaysPlayed 20 on any arrival at the farm, whatever the
        // hour, the weather or the money.
        await world.Edit((state, _) => state.GameDay = 20);
        // Only the farmer's own kind is offered (the question is a yes / no for a dog here).
        await Refused(await world.Milestone(Adopt(20, 1900, "cat")));
        await Ok(await world.Milestone(Adopt(20, 1900, "adopt")));
        var milestones = (await world.State()).Milestones;
        Assert.Equal(("dog", 2, "Bánh Bao"), (milestones.Pet, milestones.PetBreed, milestones.PetName));
        Assert.Contains("pet_adoption", milestones.Seen);
    }

    [Fact]
    public async Task ThePetIsPettedWhereItLivesAndTheBowlNeedsTheCanOnIt()
    {
        using var world = await Start("bowlfarmer");
        await world.Edit((state, progress) =>
        {
            state.GameDay = 3;
            progress.Milestones.Pet = "cat";
            progress.Milestones.PetName = "Mướp";
        });
        // Pet.checkAction: the pet is on the farm or in the farmhouse, not in town.
        await world.Move("Town", 30.5f, -30.5f);
        await Refused(await world.Milestone(new MilestoneRequest(Guid.NewGuid(), "pet", "pet", 3, 900, "Town")));
        await world.Move("FarmHouse", 5.5f, -8.5f);
        await Ok(await world.Milestone(new MilestoneRequest(Guid.NewGuid(), "pet", "pet", 3, 900, "FarmHouse")));
        Assert.Equal(12, (await world.State()).Milestones.PetFriendship);

        // Farm.performToolAction: the watering can must hit the bowl tile.
        await world.Move("Farm", 20.5f, -40.5f);
        await Refused(await world.Milestone(new MilestoneRequest(Guid.NewGuid(), "water_pet_bowl", "pet_bowl", 3, 910, "Farm")));
        Assert.Equal(0, (await world.State()).Milestones.PetBowlWateredDay);
        await world.Move("Farm", 54f, -9.5f);
        await Ok(await world.Milestone(new MilestoneRequest(Guid.NewGuid(), "water_pet_bowl", "pet_bowl", 3, 910, "Farm")));
        Assert.Equal(3, (await world.State()).Milestones.PetBowlWateredDay);
    }

    [Fact]
    public async Task APetNeverLosesFriendshipOvernightAndOnlyAFullBowlAddsSix()
    {
        using var world = await Start("nightpet");
        var calendar = DailyEventTests.LoadCalendar();
        // Two dry days in a row, so neither the rain nor the farmhouse warp touches the bowl.
        int day = 2;
        while (DailyEvents.FarmWeather.IsRain(DailyEvents.FarmWeather.ForDay(day, world.UserId, calendar)) ||
               DailyEvents.FarmWeather.IsRain(DailyEvents.FarmWeather.ForDay(day + 1, world.UserId, calendar)) ||
               DailyEvents.FarmWeather.IsRain(DailyEvents.FarmWeather.ForDay(day + 2, world.UserId, calendar)))
            day++;
        await world.Edit((state, progress) =>
        {
            state.GameDay = day;
            progress.Milestones.Pet = "dog";
            progress.Milestones.PetName = "Vàng";
            progress.Milestones.PetFriendship = 500;
            progress.Milestones.PetLastPettedDay = 0;
        });
        // Pet.dayUpdate has no decay: a night without petting or water changes nothing.
        await world.Advance(day + 1);
        Assert.Equal(500, (await world.State()).Milestones.PetFriendship);
        // A bowl filled on day + 1 is worth 6 at the next dawn, up to 1000 (maxFriendship).
        await world.Move("Farm", 54f, -9.5f);
        await Ok(await world.Milestone(new MilestoneRequest(Guid.NewGuid(), "water_pet_bowl", "pet_bowl", day + 1, 900, "Farm")));
        await world.Edit((_, progress) => progress.Milestones.PetFriendship = 997);
        await world.Advance(day + 2);
        Assert.Equal(1000, (await world.State()).Milestones.PetFriendship);
    }
}
