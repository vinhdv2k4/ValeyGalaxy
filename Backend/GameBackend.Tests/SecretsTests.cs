using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Trash cans, the Statue of Uncertainty, the Galaxy Sword, Old Master Cannoli and night events (Secrets.cs).</summary>
[Collection("Database")]
public sealed class SecretsTests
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
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            return PlayerProgress.FromJson((await db.PlayerStates.SingleAsync(s => s.UserId == UserId)).ProgressJson);
        }

        public async Task StandAt(string location, int x, int y) =>
            (await Client.PostAsJsonAsync("/api/world/presence/sync",
                new { location, x = x + 0.5f, y = 0.5f - y, facingX = 0, facingY = -1 })).EnsureSuccessStatusCode();

        public async Task<GameSnapshot> State() => (await Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;

        public Task<HttpResponseMessage> Post(string path, object body) => Client.PostAsJsonAsync(path, body);

        public Task<HttpResponseMessage> Admin(string id, string? name = null) =>
            Client.PostAsJsonAsync("/api/admin/farm", new AdminFarmRequest(Guid.NewGuid(), id, name, 0, 0, 0));
    }

    private static async Task<World> Start()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-secrets-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var settings = new Dictionary<string, string?> { ["Admin:Usernames"] = "gm", ["Admin:Password"] = "GameMaster123!" };
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "secrets.db"), "SecretsTestsSecret_2026_LongEnoughToSign",
            builder => builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings)));
        var client = factory.CreateClient();
        using (var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("gm", "GameMaster123!")))
        {
            login.EnsureSuccessStatusCode();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await login.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
        }
        (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
        Guid userId;
        using (var scope = factory.Services.CreateScope())
            userId = (await scope.ServiceProvider.GetRequiredService<GameDb>().Users.SingleAsync(u => u.Username == "gm")).Id;
        return new World { Directory = directory, Factory = factory, Client = client, UserId = userId };
    }

    private static async Task Ok(HttpResponseMessage response) =>
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());

    private static async Task Refused(HttpResponseMessage response) =>
        Assert.False(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());

    [Fact]
    public async Task EachTrashCanIsLookedIntoOnceADayAndAWitnessMinds()
    {
        using var world = await Start();
        using (var scope = world.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            db.NpcFriendships.Add(new NpcFriendship { UserId = world.UserId, NpcName = "Lewis", Points = 500 });
            await db.SaveChangesAsync();
        }
        var (x, y) = (56, 85); // the Mayor's can (Town.tbin "Garbage Mayor")
        await Refused(await world.Post("/api/game/secrets/trash", new TrashCanRequest(Guid.NewGuid(), 2, null)));
        await world.StandAt("Town", x, y + 1);
        await Ok(await world.Post("/api/game/secrets/trash", new TrashCanRequest(Guid.NewGuid(), 2, "Lewis")));
        var state = await world.State();
        Assert.Equal(1 << 2, state.TrashChecked);
        Assert.NotNull(state.TrashFind);
        Assert.Equal("Lewis", state.TrashFind!.Witness);
        Assert.Equal("adult", state.TrashFind.WitnessAge);
        using (var scope = world.Factory.Services.CreateScope())
            Assert.Equal(475, scope.ServiceProvider.GetRequiredService<GameDb>().NpcFriendships
                .Single(row => row.UserId == world.UserId && row.NpcName == "Lewis").Points);
        if (state.TrashFind.ItemId != null) Assert.Contains(state.Inventory, stack => stack.ItemId == state.TrashFind.ItemId);
        // The same can again today: refused. Another can: fine.
        await Refused(await world.Post("/api/game/secrets/trash", new TrashCanRequest(Guid.NewGuid(), 2, null)));
        await Refused(await world.Post("/api/game/secrets/trash", new TrashCanRequest(Guid.NewGuid(), 9, null)));

        // Over many days some cans hold something (20% + luck) and the Garbage Hat can turn up for veterans.
        int finds = 0;
        for (int day = 2; day < 40; day++)
        {
            await world.Edit((s, p) => { s.GameDay = day; s.InventoryJson = "[]"; if (p.Secrets != null) p.Secrets.TrashCansChecked = 30; });
            await Ok(await world.Post("/api/game/secrets/trash", new TrashCanRequest(Guid.NewGuid(), 2, null)));
            if ((await world.State()).TrashFind!.ItemId != null) finds++;
        }
        Assert.InRange(finds, 1, 30);
    }

    [Fact]
    public async Task TheJojaCanHoldsCornAndTicketsOnceTheMovieTheaterStandsThere()
    {
        using var world = await Start();
        await world.StandAt("Town", 110, 57);
        bool found = false;
        for (int day = 2; day < 400 && !found; day++)
        {
            await world.Edit((s, p) =>
            {
                s.GameDay = day;
                s.InventoryJson = "[]";
                p.Milestones.Seen.UnionWith(["community_opening", "ccMovieTheater"]);
            });
            await Ok(await world.Post("/api/game/secrets/trash", new TrashCanRequest(Guid.NewGuid(), 7, null)));
            found = (await world.State()).TrashFind!.ItemId is "object_270" or "object_809" or "corn" or "crop_corn" or "item_corn";
        }
        Assert.True(found);
    }

    [Fact]
    public async Task TheSaloonsVendingMachineSellsAColaFor75g()
    {
        using var world = await Start();
        await world.Edit((s, _) => { s.Money = 100; s.InventoryJson = "[]"; });
        await Refused(await world.Post("/api/game/joja/cola", new JojaRequest(Guid.NewGuid())));
        await world.StandAt("Saloon", 37, 18);
        var once = new JojaRequest(Guid.NewGuid());
        await Ok(await world.Post("/api/game/joja/cola", once));
        await Ok(await world.Post("/api/game/joja/cola", once));
        var state = await world.State();
        Assert.Equal(25, state.Money);
        Assert.Equal(1, Assert.Single(state.Inventory).Amount);
        await Refused(await world.Post("/api/game/joja/cola", new JojaRequest(Guid.NewGuid())));
    }

    [Fact]
    public async Task TheStatueOfUncertaintyForgetsASkillsProfessionsFor10000g()
    {
        using var world = await Start();
        await world.Edit((state, progress) =>
        {
            state.SkillsJson = "[15000,0,0,0,0]"; // farming 10
            state.Money = 12_000;
            progress.Professions = new() { 0, 2, 6 };
        });
        await Refused(await world.Post("/api/game/secrets/dog-statue", new DogStatueRequest(Guid.NewGuid(), 0)));
        await world.StandAt("Sewer", 7, 21);
        await Refused(await world.Post("/api/game/secrets/dog-statue", new DogStatueRequest(Guid.NewGuid(), 2)));
        await Ok(await world.Post("/api/game/secrets/dog-statue", new DogStatueRequest(Guid.NewGuid(), 0)));
        var state = await world.State();
        Assert.Equal(2_000, state.Money);
        Assert.Equal(new[] { 6 }, state.Professions);
        // Already forgotten: the next try is refused and costs nothing.
        await Refused(await world.Post("/api/game/secrets/dog-statue", new DogStatueRequest(Guid.NewGuid(), 0)));
        // The professions are chosen again at levels 5 and 10.
        await Ok(await world.Post("/api/game/profession", new ProfessionRequest(Guid.NewGuid(), 0, 5, 1)));
        await Ok(await world.Post("/api/game/profession", new ProfessionRequest(Guid.NewGuid(), 0, 10, 5)));
        Assert.Equal(new[] { 1, 5, 6 }, (await world.State()).Professions);
    }

    [Fact]
    public async Task APrismaticShardBetweenThePillarsBecomesTheGalaxySwordOnce()
    {
        using var world = await Start();
        await world.Edit((state, _) => state.InventoryJson = JsonSerializer.Serialize(new[]
            { new StackEntry { Slot = 0, ItemId = "object_74", Amount = 2 } }));
        await world.StandAt("Desert", 20, 20);
        await Refused(await world.Post("/api/game/secrets/galaxy-sword", new SecretItemRequest(Guid.NewGuid(), 0)));
        await world.StandAt("Desert", 37, 11);
        await Refused(await world.Post("/api/game/secrets/galaxy-sword", new SecretItemRequest(Guid.NewGuid(), 3)));
        await Ok(await world.Post("/api/game/secrets/galaxy-sword", new SecretItemRequest(Guid.NewGuid(), 0)));
        var state = await world.State();
        Assert.Contains(state.Inventory, stack => stack.ItemId == "weapon_4");
        Assert.Equal(1, state.Inventory.Single(stack => stack.ItemId == "object_74").Amount);
        Assert.Contains("galaxySword", state.SecretFlags);
        await Refused(await world.Post("/api/game/secrets/galaxy-sword", new SecretItemRequest(Guid.NewGuid(), 0)));
    }

    [Fact]
    public async Task OldMasterCannoliTradesASweetGemBerryForAStardropOnce()
    {
        using var world = await Start();
        await world.Edit((state, _) => state.InventoryJson = JsonSerializer.Serialize(new[]
            { new StackEntry { Slot = 1, ItemId = "object_417", Amount = 2 } }));
        await world.StandAt("Woods", 8, 8);
        await Ok(await world.Post("/api/game/secrets/cannoli", new SecretItemRequest(Guid.NewGuid(), 1)));
        var state = await world.State();
        Assert.Contains(state.Inventory, stack => stack.ItemId == "object_434");
        Assert.Contains("CF_Statue", state.SecretFlags);
        await Refused(await world.Post("/api/game/secrets/cannoli", new SecretItemRequest(Guid.NewGuid(), 1)));
    }

    [Fact]
    public async Task NightEventsLeaveAnOwlACapsuleAMeteoriteAndAVoidEgg()
    {
        using var world = await Start();
        await Ok(await world.Admin("night_event", "owl"));
        var state = await world.State();
        Assert.Equal("owl", state.FarmEvent!.Kind);
        Assert.Contains(state.PlacedObjects, item => item.ItemId == "big_craftable_95" && item.Location == "Farm");

        await Ok(await world.Admin("night_event", "capsule"));
        Assert.Contains((await world.State()).PlacedObjects, item => item.ItemId == "big_craftable_96");
        await Ok(await world.Admin("capsule_open"));
        state = await world.State();
        Assert.Contains(state.PlacedObjects, item => item.ItemId == "big_craftable_98");
        Assert.DoesNotContain(state.PlacedObjects, item => item.ItemId == "big_craftable_96");

        await Ok(await world.Admin("night_event", "meteorite"));
        state = await world.State();
        var rock = Assert.Single(state.FarmDebris, debris => debris.Kind == "meteorite");
        Assert.Equal(new FarmEventRecord(state.GameDay, "meteorite", rock.X, rock.Y), state.FarmEvent);
        // Only a gold pickaxe breaks it; it leaves iridium ore, stone and geodes on the ground.
        await world.StandAt("Farm", rock.X, rock.Y + 1);
        var clear = new NaturalResourceRequest(Guid.NewGuid(), "Farm", rock.X, rock.Y, "meteorite", false);
        await Refused(await world.Post("/api/game/resources/clear", clear));
        await world.Edit((s, _) =>
        {
            var bag = JsonSerializer.Deserialize<List<StackEntry>>(s.InventoryJson)!;
            bag.RemoveAll(stack => stack.ItemId == "pickaxe");
            bag.Add(new StackEntry { Slot = 11, ItemId = "tool_GoldPickaxe", Amount = 1 });
            s.InventoryJson = JsonSerializer.Serialize(bag);
        });
        await Ok(await world.Post("/api/game/resources/clear", clear with { RequestId = Guid.NewGuid() }));
        state = await world.State();
        Assert.DoesNotContain(state.FarmDebris, debris => debris.Kind == "meteorite");
        Assert.Equal(14, state.FruitTreeDrops.Where(drop => drop.X == rock.X && drop.Y == rock.Y).Sum(drop => drop.Amount));

        // No Big Coop: the witch finds nowhere to go.
        await Refused(await world.Admin("night_event", "witch"));
    }
}
