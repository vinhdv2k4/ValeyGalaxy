using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

[Collection("Database")]
public sealed class FishPondTests
{
    private const int PondX = 50, PondY = 17;

    private sealed class World : IDisposable
    {
        public required string Directory;
        public required Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Factory;
        public required HttpClient Client;
        public required Guid UserId;
        public int Day = 1;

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

        public Task AtPond() => Move("Farm", PondX + 2.5f, 0.5f - (PondY + 5));

        public async Task NextDay()
        {
            Day++;
            using var response = await Client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), Day));
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }

        public Task<HttpResponseMessage> Pond(string action, string pondId, int slot = -1, string? itemId = null) =>
            Client.PostAsJsonAsync("/api/game/fishpond/" + action, new FishPondRequest(Guid.NewGuid(), pondId, slot, itemId));

        public async Task<string> Ok(string action, string pondId, int slot = -1, string? itemId = null)
        {
            using var response = await Pond(action, pondId, slot, itemId);
            string body = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, body);
            return body;
        }

        public async Task<string> Refused(string action, string pondId, int slot = -1, string? itemId = null)
        {
            using var response = await Pond(action, pondId, slot, itemId);
            string body = await response.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            return body;
        }

        public async Task Bag(params (string Id, int Amount)[] items) => await Edit((state, _) =>
            state.InventoryJson = JsonSerializer.Serialize(items.Select((item, slot) =>
                new StackEntry { Slot = slot, ItemId = item.Id, Amount = item.Amount }).ToList()));

        /// <summary>A finished pond at (PondX, PondY), optionally already stocked.</summary>
        public async Task<string> FinishedPond(Action<FishPondState>? stock = null)
        {
            var id = Guid.NewGuid();
            await Edit((_, progress) =>
            {
                progress.RanchHomes.Add(new RanchBuilding(id, "FishPond", PondX, PondY, 0, 1, 1));
                var pond = new FishPondState();
                stock?.Invoke(pond);
                (progress.FishPonds ??= new())[id] = pond;
            });
            return id.ToString();
        }
    }

    private static async Task<World> Start(string name, params (string Id, int Amount)[] items)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-pond-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "pond.db"),
            "FishPondTestsSecret_2026_LongEnoughToSignTokens");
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
            state.BagSize = 36;
            state.Money = 50_000;
            progress.FarmDebris.Clear();
        });
        await world.Bag(items);
        return world;
    }

    [Fact]
    public async Task RobinBuildsAFiveByFivePondForStoneSeaweedAndAlgaeInTwoDays()
    {
        using var world = await Start("pondbuilder", ("stone", 250), ("fish_152", 5), ("fish_153", 4));
        await world.Move("ScienceHouse", 8.5f, -19.5f);
        using (var short_ = await world.Client.PostAsJsonAsync("/api/game/ranch/build",
                   new RanchBuildRequest(Guid.NewGuid(), "FishPond", 1, null, PondX, PondY)))
            Assert.Equal(HttpStatusCode.BadRequest, short_.StatusCode);
        await world.Bag(("stone", 250), ("fish_152", 5), ("fish_153", 5));
        using (var order = await world.Client.PostAsJsonAsync("/api/game/ranch/build",
                   new RanchBuildRequest(Guid.NewGuid(), "FishPond", 1, null, PondX, PondY)))
            Assert.True(order.IsSuccessStatusCode, await order.Content.ReadAsStringAsync());
        var ordered = await world.State();
        Assert.Equal(45_000, ordered.Money);
        Assert.Equal(50, ordered.Inventory.Single(s => s.ItemId == "stone").Amount);
        Assert.DoesNotContain(ordered.Inventory, s => s.ItemId is "fish_152" or "fish_153");
        var site = Assert.Single(ordered.RanchHomes);
        Assert.Equal((5, 5), (site.Width, site.Height));
        var pond = Assert.Single(ordered.FishPonds);
        Assert.Null(pond.Fish);
        // FishPond.performActionOnConstruction: (x / 3 + y / 3) % 3.
        Assert.Equal((PondX / 3 + PondY / 3) % 3, pond.NettingStyle);

        await world.Bag(("fish_142", 1));
        await world.AtPond();
        await world.Refused("add", site.Id.ToString(), 0, "fish_142");
        await world.NextDay();
        await world.NextDay();
        Assert.Equal(1, (await world.State()).RanchHomes.Single().Level);
        await world.Ok("add", site.Id.ToString(), 0, "fish_142");
    }

    [Fact]
    public async Task RobinTakesSeaweedFromAnySourceAsTheSameItem()
    {
        using var world = await Start("pondseaweed", ("stone", 200), ("object_152", 3), ("fish_152", 2), ("fish_153", 5));
        await world.Move("ScienceHouse", 8.5f, -19.5f);
        using (var order = await world.Client.PostAsJsonAsync("/api/game/ranch/build",
                   new RanchBuildRequest(Guid.NewGuid(), "FishPond", 1, null, PondX, PondY)))
            Assert.True(order.IsSuccessStatusCode, await order.Content.ReadAsStringAsync());
        var state = await world.State();
        Assert.DoesNotContain(state.Inventory, s => s.ItemId is "object_152" or "fish_152" or "fish_153" or "stone");
    }

    [Fact]
    public async Task TheLastRequestLiftsANinePondToTenAndAFullCrabPondSendsWillyWithAPearl()
    {
        using var world = await Start("pondcrabs");
        string id = await world.FinishedPond(pond =>
        {
            // Crabs sell for 100g: a new crab or a request every 3 days.
            pond.Fish = "fish_717"; pond.Population = 9; pond.MaxOccupants = 9; pond.LastUnlockedGate = 8;
            pond.DaysSinceSpawn = 2;
        });
        await world.NextDay();
        var asking = (await world.State()).FishPonds.Single();
        Assert.True(asking.HasUnresolvedNeeds);
        await world.Bag((asking.NeededItem!, asking.NeededCount));
        await world.AtPond();
        for (int i = 0; i < asking.NeededCount; i++) await world.Ok("give", id, 0, asking.NeededItem);
        Assert.Equal(10, (await world.State()).FishPonds.Single().MaxOccupants);
        Assert.False((await world.State()).FullCrabPondPending);
        for (int day = 0; day < 12 && (await world.State()).FishPonds.Single().Population < 10; day++) await world.NextDay();
        Assert.Equal(10, (await world.State()).FishPonds.Single().Population);
        if (!(await world.State()).FullCrabPondPending) await world.NextDay();
        Assert.True((await world.State()).FullCrabPondPending);
        await world.Bag();
        await world.Ok("willy", "");
        var heard = await world.State();
        Assert.False(heard.FullCrabPondPending);
        Assert.Single(heard.Inventory, s => s.ItemId.EndsWith("797"));
        await world.Refused("willy", "");
    }

    [Fact]
    public async Task OnlyOneKindOfLegalFishGoesInUntilThePondIsFull()
    {
        using var world = await Start("pondstocker", ("fish_142@2", 4), ("fish_163", 1), ("fish_152", 1),
            ("fish_136", 1), ("object_393", 1), ("object_24", 1));
        string id = await world.FinishedPond();
        await world.AtPond();
        await world.Refused("add", id, 1, "fish_163");   // Legend: fish_legendary
        await world.Refused("add", id, 2, "fish_152");   // Seaweed
        await world.Refused("add", id, 5, "object_24");  // not a fish
        for (int i = 0; i < 3; i++) await world.Ok("add", id, 0, "fish_142@2");
        var pond = (await world.State()).FishPonds.Single();
        Assert.Equal("fish_142", pond.Fish);
        Assert.Equal(3, pond.Population);
        Assert.Equal(3, pond.MaxOccupants);
        Assert.Equal(1, pond.SpawnTime); // Carp sells for 30g
        await world.Refused("add", id, 0, "fish_142@2");  // PondFull
        await world.Refused("add", id, 3, "fish_136");    // WrongFishType
        await world.Refused("add", id, 4, "object_393");  // WrongFishTypeCoral
        await world.Move("Farm", 10.5f, -40.5f);
        await world.Refused("add", id, 3, "fish_136");    // too far away
    }

    [Fact]
    public async Task FishSpawnPerSpawnTimeAndAFullPondAsksForItemsToGrow()
    {
        using var world = await Start("pondbreeder", ("fish_142", 1));
        string id = await world.FinishedPond();
        await world.AtPond();
        await world.Ok("add", id, 0, "fish_142");
        await world.NextDay();
        Assert.Equal(2, (await world.State()).FishPonds.Single().Population);
        await world.NextDay();
        Assert.Equal(3, (await world.State()).FishPonds.Single().Population);
        await world.NextDay();
        var asking = (await world.State()).FishPonds.Single();
        Assert.Equal(3, asking.Population);
        Assert.True(asking.HasUnresolvedNeeds);
        Assert.NotNull(asking.NeededItem);
        Assert.InRange(asking.NeededCount, 1, 20);

        int xpBefore = (await world.State()).SkillExperience[1];
        await world.Bag((asking.NeededItem!, asking.NeededCount), ("object_24", 1));
        await world.AtPond();
        await world.Refused("give", id, 1, "object_24");
        for (int i = 0; i < asking.NeededCount; i++) await world.Ok("give", id, 0, asking.NeededItem);
        var resolved = await world.State();
        var pond = resolved.FishPonds.Single();
        Assert.True(pond.HasCompletedRequest);
        Assert.Equal(5, pond.MaxOccupants);
        Assert.Equal(4, pond.LastUnlockedGate);
        // ResolveNeeds: SpawnTime * 5 + 20 fishing experience.
        Assert.Equal(xpBefore + 25, resolved.SkillExperience[1]);
        await world.NextDay();
        pond = (await world.State()).FishPonds.Single();
        Assert.False(pond.HasCompletedRequest);
        Assert.Null(pond.NeededItem);
        Assert.Equal(4, pond.Population);
    }

    [Fact]
    public async Task AFullPondMakesRoeThatIsCollectedWithFishingExperience()
    {
        using var world = await Start("pondroe");
        string id = await world.FinishedPond(pond =>
        {
            pond.Fish = "fish_698"; pond.Population = 10; pond.MaxOccupants = 10; pond.LastUnlockedGate = 8;
        });
        FishPondStatus? pond = null;
        for (int day = 0; day < 10 && pond?.Output == null; day++)
        {
            await world.NextDay();
            pond = (await world.State()).FishPonds.Single();
        }
        Assert.Equal("object_812#fish_698", pond!.Output);
        Assert.InRange(pond.OutputAmount, 1, 3);
        int xpBefore = (await world.State()).SkillExperience[1];
        await world.AtPond();
        await world.Ok("collect", id);
        var after = await world.State();
        Assert.Equal(pond.OutputAmount, after.Inventory.Single(s => s.ItemId == "object_812#fish_698").Amount);
        Assert.Null(after.FishPonds.Single().Output);
        // Sturgeon roe sells for 30 + 200 / 2 = 130g: 130 * 0.04 + 10 experience.
        Assert.Equal(xpBefore + 15, after.SkillExperience[1]);
        await world.Refused("collect", id);

        using var scope = world.Factory.Services.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<IItemCatalog>();
        Assert.True(catalog.TryGet("object_812#fish_698", out var roe));
        Assert.Equal(130, roe.SellPrice);
        Assert.True(catalog.TryGet("object_447#fish_142", out var aged));
        Assert.Equal(90, aged.SellPrice); // Object: Aged Roe is twice the Carp Roe (45g)
    }

    [Fact]
    public async Task FishingInThePondTakesOneFishOutWithoutCountingIt()
    {
        using var world = await Start("pondangler", ("fishing_rod", 1));
        string id = await world.FinishedPond(pond =>
        {
            pond.Fish = "fish_136"; pond.Population = 2; pond.MaxOccupants = 3;
        });
        await world.AtPond();
        using var response = await world.Client.PostAsJsonAsync("/api/game/fishpond/fish",
            new FishPondRequest(Guid.NewGuid(), id));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var hooked = (await response.Content.ReadFromJsonAsync<FishPondCatchResponse>())!;
        Assert.Equal("fish_136", hooked.FishItemId);
        Assert.False(hooked.Pulled);
        Assert.Equal(1, hooked.Snapshot.FishPonds.Single().Population);

        using (var scope = world.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            var attempt = await db.FishingAttempts.SingleAsync(a => a.Id == hooked.AttemptId);
            attempt.StartedUtc = attempt.StartedUtc.AddSeconds(-5);
            await db.SaveChangesAsync();
        }
        using (var caught = await world.Client.PostAsJsonAsync("/api/game/fish/catch",
                   new CatchFishRequest(Guid.NewGuid(), hooked.AttemptId)))
            Assert.True(caught.IsSuccessStatusCode, await caught.Content.ReadAsStringAsync());
        var state = await world.State();
        Assert.Equal(1, state.Inventory.Single(s => s.ItemId == "fish_136").Amount);
        Assert.DoesNotContain(state.FishCaught, entry => entry.ItemId == "fish_136");
    }

    [Fact]
    public async Task EmptyingThePondLetsAnotherFishInAndWaterTakesTheFishColour()
    {
        using var world = await Start("pondcleaner", ("fish_796", 1));
        string id = await world.FinishedPond(pond =>
        {
            pond.Fish = "fish_142"; pond.Population = 3; pond.MaxOccupants = 3;
        });
        await world.AtPond();
        await world.Ok("empty", id);
        var empty = (await world.State()).FishPonds.Single();
        Assert.Null(empty.Fish);
        Assert.Equal(0, empty.Population);
        await world.Ok("add", id, 0, "fish_796");
        await world.Ok("netting", id);
        await world.Edit((_, progress) => progress.FishPonds!.Values.Single().Population = 3);
        await world.NextDay();
        var slimejack = (await world.State()).FishPonds.Single();
        Assert.Equal([60, 255, 60], slimejack.WaterColor);
        Assert.Equal(((PondX / 3 + PondY / 3) % 3 + 1) % 4, slimejack.NettingStyle);
    }
}
