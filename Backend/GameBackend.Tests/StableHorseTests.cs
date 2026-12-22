using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

[Collection("Database")]
public sealed class StableHorseTests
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

        public Task<HttpResponseMessage> Post<T>(string path, T body) => Client.PostAsJsonAsync(path, body);
    }

    private static async Task<World> Start(string name, params (string Id, int Amount)[] items)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-horse-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "horse.db"),
            "StableHorseTestsSecret_2026_LongEnoughToSign");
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

    private static async Task Ok(HttpResponseMessage response)
    {
        using (response) Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task Refused(HttpResponseMessage response)
    {
        using (response) Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task RobinBuildsAStableWhoseHorseIsNamedRiddenAndBackHomeInTheMorning()
    {
        using var world = await Start("rider", ("object_709", 200), ("object_335", 10));
        await world.Move("ScienceHouse", 8.5f, -19.5f);
        await Ok(await world.Post("/api/game/ranch/build", new RanchBuildRequest(Guid.NewGuid(), "Stable", 1, null, 50, 17)));
        var ordered = await world.State();
        // Blueprint "Stable": 10,000g, 100 hardwood, 5 iron bars, two days.
        Assert.Equal(40_000, ordered.Money);
        Assert.Equal(100, ordered.Inventory.Single(s => s.ItemId == "object_709").Amount);
        Assert.Equal(5, ordered.Inventory.Single(s => s.ItemId == "object_335").Amount);
        Assert.Null(ordered.Horse);

        await world.Advance(2);
        await world.Advance(3);
        var built = await world.State();
        Assert.Equal(1, built.RanchHomes.Single().Level);
        var horse = built.Horse!;
        // Stable.grabHorse: tile (tileX + 1, tileY + 1), facing left, no name yet.
        Assert.Equal("Farm", horse.Location);
        Assert.Equal(51.875f, horse.X);
        Assert.Equal(-17.5f, horse.Y);
        Assert.Equal(3, horse.Facing);
        Assert.Equal("", horse.Name);
        Assert.False(horse.Ridden);

        // One stable per farm (CarpenterMenu: fewer stables than cabins + 1).
        await world.Move("ScienceHouse", 8.5f, -19.5f);
        await Refused(await world.Post("/api/game/ranch/build", new RanchBuildRequest(Guid.NewGuid(), "Stable", 1, null, 40, 25)));

        await world.Move("Farm", 20.5f, -40.5f);
        await Refused(await world.Post("/api/game/horse/name", new HorseNameRequest(Guid.NewGuid(), "Bolt")));
        await world.Move("Farm", 51.5f, -18.5f);
        // An unnamed horse asks for a name before anyone gets on.
        await Refused(await world.Post("/api/game/horse/mount", new HorseMountRequest(Guid.NewGuid())));
        await Refused(await world.Post("/api/game/horse/name", new HorseNameRequest(Guid.NewGuid(), "   ")));
        // Horse.nameHorse: a villager's name gets a trailing space.
        await Ok(await world.Post("/api/game/horse/name", new HorseNameRequest(Guid.NewGuid(), "Abigail")));
        Assert.Equal("Abigail ", (await world.State()).Horse!.Name);
        await Refused(await world.Post("/api/game/horse/name", new HorseNameRequest(Guid.NewGuid(), "Bolt")));

        await Ok(await world.Post("/api/game/horse/mount", new HorseMountRequest(Guid.NewGuid())));
        Assert.True((await world.State()).Horse!.Ridden);
        await Refused(await world.Post("/api/game/horse/mount", new HorseMountRequest(Guid.NewGuid())));

        // Ridden to Town and left there, where the farmer stands.
        await world.Move("Town", 30.5f, -60.5f);
        await Refused(await world.Post("/api/game/horse/dismount", new HorseDismountRequest(Guid.NewGuid(), "Town", 80f, -10f, 2)));
        await Ok(await world.Post("/api/game/horse/dismount", new HorseDismountRequest(Guid.NewGuid(), "Town", 30.5f, -60.25f, 1)));
        var parked = (await world.State()).Horse!;
        Assert.Equal(("Town", 30.5f, -60.25f, 1, false), (parked.Location, parked.X, parked.Y, parked.Facing, parked.Ridden));
        await Refused(await world.Post("/api/game/horse/dismount", new HorseDismountRequest(Guid.NewGuid(), "Town", 30.5f, -60.25f, 1)));

        // Stable.dayUpdate: back in the stable, facing left.
        await world.Advance(4);
        var morning = (await world.State()).Horse!;
        Assert.Equal(("Farm", 51.875f, -17.5f, 3, false), (morning.Location, morning.X, morning.Y, morning.Facing, morning.Ridden));
        Assert.Equal("Abigail ", morning.Name);
    }

    [Fact]
    public async Task ARiderGoingIntoABuildingLeavesTheHorseAtTheDoorAndTheMorningUndoesARideLeftOpen()
    {
        using var world = await Start("doorstep");
        var stable = Guid.NewGuid();
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(new RanchBuilding(stable, "Stable", 50, 17, 0, 1, 1));
            progress.Horse = new HorseState { StableId = stable, Name = "Bolt", Location = "Farm", X = 51.875f, Y = -17.5f };
        });
        await world.Move("Farm", 51.5f, -18f);
        await Ok(await world.Post("/api/game/horse/mount", new HorseMountRequest(Guid.NewGuid())));
        // The presence already shows the farmer inside: the horse still stays at the door outside.
        await world.Move("FarmHouse", 3.5f, -9.5f);
        await Ok(await world.Post("/api/game/horse/dismount", new HorseDismountRequest(Guid.NewGuid(), "Farm", 64.5f, -15.25f, 0)));
        Assert.Equal(("Farm", 64.5f), ((await world.State()).Horse!.Location, (await world.State()).Horse!.X));

        await world.Move("Farm", 64.5f, -15.5f);
        await Ok(await world.Post("/api/game/horse/mount", new HorseMountRequest(Guid.NewGuid())));
        await world.Advance(2);
        var morning = (await world.State()).Horse!;
        Assert.False(morning.Ridden);
        Assert.Equal((51.875f, -17.5f), (morning.X, morning.Y));
    }

    [Fact]
    public async Task AHatGoesOnTheHorseAndComesBackWithTheNextHat()
    {
        using var world = await Start("milliner", ("hat_5", 1), ("hat_7", 1), ("object_24", 1));
        var stable = Guid.NewGuid();
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(new RanchBuilding(stable, "Stable", 50, 17, 0, 1, 1));
            progress.Horse = new HorseState { StableId = stable, Name = "Bolt", Location = "Farm", X = 51.875f, Y = -17.5f };
        });
        await world.Move("Farm", 51.5f, -18.5f);
        await Refused(await world.Post("/api/game/horse/hat", new HorseHatRequest(Guid.NewGuid(), 2)));
        await Ok(await world.Post("/api/game/horse/hat", new HorseHatRequest(Guid.NewGuid(), 0)));
        var hatted = await world.State();
        Assert.Equal("hat_5", hatted.Horse!.Hat);
        Assert.DoesNotContain(hatted.Inventory, s => s.ItemId == "hat_5");

        // Horse.checkAction: a hat in hand knocks the horse's hat off as debris at the horse's tile
        // (Game1.createItemDebris); the new one stays in hand.
        await Ok(await world.Post("/api/game/horse/hat", new HorseHatRequest(Guid.NewGuid(), 1)));
        var bare = await world.State();
        Assert.Null(bare.Horse!.Hat);
        Assert.DoesNotContain(bare.Inventory, s => s.ItemId == "hat_5");
        Assert.Contains(bare.Inventory, s => s.ItemId == "hat_7");
        var dropped = Assert.Single(bare.FruitTreeDrops);
        Assert.Equal(("Farm", 51, 18, "hat_5", 1), (dropped.Location, dropped.X, dropped.Y, dropped.ItemId, dropped.Amount));
        // Picked up like any ground item: from within reach only.
        await world.Move("Farm", 20.5f, -40.5f);
        await Refused(await world.Post("/api/game/fruit-trees/pickup", new FruitTreeRequest(Guid.NewGuid(), "Farm", 51, 18)));
        await world.Move("Farm", 51.5f, -18.5f);
        await Ok(await world.Post("/api/game/fruit-trees/pickup", new FruitTreeRequest(Guid.NewGuid(), "Farm", 51, 18)));
        var picked = await world.State();
        Assert.Contains(picked.Inventory, s => s.ItemId == "hat_5");
        Assert.Empty(picked.FruitTreeDrops);

        // A rebuilt stable brings a new horse: same name (Farmer.horseName), no hat, at the new stable.
        await Ok(await world.Post("/api/game/horse/hat", new HorseHatRequest(Guid.NewGuid(), 1)));
        var rebuilt = Guid.NewGuid();
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Clear();
            progress.RanchHomes.Add(new RanchBuilding(rebuilt, "Stable", 30, 30, 0, 1, 1));
        });
        var fresh = (await world.State()).Horse!;
        Assert.Equal(("Bolt", (string?)null, 31.875f, -30.5f), (fresh.Name, fresh.Hat, fresh.X, fresh.Y));
        await world.Edit((_, progress) => progress.RanchHomes.Clear());
        Assert.Null((await world.State()).Horse);
    }

    [Fact]
    public async Task WeedsStonesAndTreesStopABuildingButGrassIsClearedUnderIt()
    {
        using var world = await Start("siteclear", ("object_709", 100), ("object_335", 5));
        await world.Edit((_, progress) =>
        {
            progress.FarmDebris.Add(new FarmDebrisState { X = 51, Y = 18, Kind = "stone", Index = 343 });
            progress.FarmDebris.Add(new FarmDebrisState { X = 41, Y = 26, Kind = "grass", Stage = 4 });
            progress.FarmDebris.Add(new FarmDebrisState { X = 45, Y = 26, Kind = "grass", Stage = 4 });
        });
        await world.Move("ScienceHouse", 8.5f, -19.5f);
        await Refused(await world.Post("/api/game/ranch/build", new RanchBuildRequest(Guid.NewGuid(), "Stable", 1, null, 50, 17)));
        await Ok(await world.Post("/api/game/ranch/build", new RanchBuildRequest(Guid.NewGuid(), "Stable", 1, null, 40, 25)));
        var state = await world.State();
        Assert.DoesNotContain(state.FarmDebris, d => d.X == 41 && d.Y == 26);
        Assert.Contains(state.FarmDebris, d => d.X == 45 && d.Y == 26);
        Assert.Contains(state.FarmDebris, d => d.Kind == "stone");
    }

    [Fact]
    public async Task TheHorseFluteCallsTheHorseToTheFarmersTile()
    {
        using var world = await Start("flutist", ("object_911", 1));
        var stable = Guid.NewGuid();
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(new RanchBuilding(stable, "Stable", 50, 17, 0, 1, 1));
            progress.Horse = new HorseState { StableId = stable, Name = "Bolt", Location = "Farm", X = 51.875f, Y = -17.5f };
        });
        await world.Move("Town", 20.5f, -29.5f);
        await Refused(await world.Post("/api/game/horse/flute", new HorseFluteRequest(Guid.NewGuid(), "Town", 40, 30)));
        await Ok(await world.Post("/api/game/horse/flute", new HorseFluteRequest(Guid.NewGuid(), "Town", 20, 30)));
        var called = (await world.State()).Horse!;
        Assert.Equal(("Town", 20.875f, -29.5f), (called.Location, called.X, called.Y));
        // The flute is not used up.
        Assert.Contains((await world.State()).Inventory, s => s.ItemId == "object_911");

        await Ok(await world.Post("/api/game/horse/mount", new HorseMountRequest(Guid.NewGuid())));
        await Refused(await world.Post("/api/game/horse/flute", new HorseFluteRequest(Guid.NewGuid(), "Town", 20, 30)));
        await world.Edit((state, _) => state.InventoryJson = "[]");
        await Ok(await world.Post("/api/game/horse/dismount", new HorseDismountRequest(Guid.NewGuid(), "Town", 20.5f, -29.5f, 2)));
        await Refused(await world.Post("/api/game/horse/flute", new HorseFluteRequest(Guid.NewGuid(), "Town", 20, 30)));
    }

    [Fact]
    public async Task OthersAreToldWhoRidesAndWhatHatTheHorseWears()
    {
        using var world = await Start("showrider");
        using (var plain = await world.Post("/api/world/presence/sync",
                   new WorldPlayerSyncRequest(10.5f, -10.5f, 0, 1, "Town", HorseHat: "")))
            Assert.True(plain.IsSuccessStatusCode, await plain.Content.ReadAsStringAsync());
        using (var riding = await world.Post("/api/world/presence/sync",
                   new WorldPlayerSyncRequest(10.5f, -10.5f, 0, 1, "Town", Riding: true, HorseHat: "hat_5")))
            Assert.True(riding.IsSuccessStatusCode, await riding.Content.ReadAsStringAsync());
        using (var bad = await world.Post("/api/world/presence/sync",
                   new WorldPlayerSyncRequest(10.5f, -10.5f, 0, 1, "Town", Riding: true, HorseHat: "object_24")))
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }

    [Fact]
    public async Task TheAdminCanGiveTheFluteAndHatsAndPlaceAStable()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-horse-admin-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        try
        {
            var settings = new Dictionary<string, string?> { ["Admin:Usernames"] = "gm", ["Admin:Password"] = "GameMaster123!" };
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "admin.db"),
                "StableHorseAdminSecret_2026_LongEnough!",
                builder => builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings)));
            using var admin = factory.CreateClient();
            using (var login = await admin.PostAsJsonAsync("/api/auth/login", new LoginRequest("gm", "GameMaster123!")))
                admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                    (await login.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await admin.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            using (var scope = factory.Services.CreateScope())
            {
                var catalog = scope.ServiceProvider.GetRequiredService<IItemCatalog>();
                Assert.True(catalog.TryGet("object_911", out _));
                Assert.True(catalog.TryGet("hat_5", out _));
            }
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var row = await db.PlayerStates.SingleAsync();
                var progress = PlayerProgress.FromJson(row.ProgressJson);
                FarmSiteHelper.ClearMapDebris(progress, 45, 15, 15, 10);
                row.ProgressJson = JsonSerializer.Serialize(progress);
                await db.SaveChangesAsync();
            }
            await Ok(await admin.PostAsJsonAsync("/api/admin/farm", new AdminFarmRequest(Guid.NewGuid(), "stable", null, 0, 51, 19)));
            await Refused(await admin.PostAsJsonAsync("/api/admin/farm", new AdminFarmRequest(Guid.NewGuid(), "stable", null, 0, 30, 30)));
            var state = (await admin.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
            Assert.Equal((50, 17, 1), (state.RanchHomes.Single().X, state.RanchHomes.Single().Y, state.RanchHomes.Single().Level));
            Assert.Equal((51.875f, -17.5f), (state.Horse!.X, state.Horse.Y));
        }
        finally
        {
            try { System.IO.Directory.Delete(directory, true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task NamingIsAnnouncedAndAHorseLeftInTownIsSeenByOthersThere()
    {
        using var world = await Start("townrider");
        var stable = Guid.NewGuid();
        await world.Edit((_, progress) =>
        {
            progress.RanchHomes.Add(new RanchBuilding(stable, "Stable", 50, 17, 0, 1, 1));
            progress.Horse = new HorseState { StableId = stable, Location = "Farm", X = 51.875f, Y = -17.5f };
        });
        await world.Move("Farm", 51.5f, -18.5f);
        await Ok(await world.Post("/api/game/horse/name", new HorseNameRequest(Guid.NewGuid(), "Comet")));
        await Ok(await world.Post("/api/game/horse/mount", new HorseMountRequest(Guid.NewGuid())));
        await world.Move("Town", 30.5f, -60.5f);
        await Ok(await world.Post("/api/game/horse/dismount", new HorseDismountRequest(Guid.NewGuid(), "Town", 30.5f, -60.5f, 2)));

        using var other = world.Factory.CreateClient();
        using (var registration = await other.PostAsJsonAsync("/api/auth/register",
                   new RegisterRequest("townwalker", "townwalker@example.com", "Password123!", "Password123!")))
            other.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await registration.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
        (await other.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
        using var seen = await other.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(31f, -61f, 0, 1, "Town"));
        var reply = (await seen.Content.ReadFromJsonAsync<WorldSyncResponse>())!;
        var horse = Assert.Single(reply.Horses, parked => parked.Name == "Comet");
        Assert.Equal(("Comet", 30.5f, -60.5f), (horse.Name, horse.X, horse.Y));
        Assert.Contains(reply.Announcements, message => message.Text.Contains("'Comet'"));

        // Back at the farm (or ridden), nobody else sees it.
        await world.Advance(2);
        (await world.Client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
        using var gone = await other.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(31f, -61f, 0, 1, "Town"));
        Assert.DoesNotContain((await gone.Content.ReadFromJsonAsync<WorldSyncResponse>())!.Horses, parked => parked.Name == "Comet");
    }
}
