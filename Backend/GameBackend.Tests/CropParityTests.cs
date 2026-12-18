using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DailyEvents;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Parity audit module 1 (Crop.cs, HoeDirt.cs, Data/Crops 1.5).</summary>
[Collection("Database")]
public sealed class CropParityTests
{
    private const string TestSecret = "CropParityTestsSecret_2026_MustBeLongEnough!!";

    private static DailyEventCalendar Calendar() =>
        new(JsonSerializer.Deserialize<DailyEventFile>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ContentData", "DailyEvents.json")),
            new JsonSerializerOptions { IncludeFields = true })!);

    [Fact]
    public void CropDataMatchesDataCrops()
    {
        var calendar = Calendar();
        DailyEventCrop Seed(string id) => calendar.FindCrop(id) ?? throw new Xunit.Sdk.XunitException("no crop " + id);
        // Every seed Pierre and Joja sell grows (SeedShop.shopStock / getJojaStock).
        foreach (string id in new[] { "seeds_parsnip", "seeds_green_bean", "seeds_cauliflower", "seeds_potato", "seeds_tulip",
                     "seeds_kale", "seeds_jazz", "seeds_garlic", "seeds_rice", "seeds_melon", "seeds_tomato", "seeds_blueberry",
                     "seeds_pepper", "seeds_wheat", "seeds_radish", "seeds_poppy", "seeds_spangle", "seeds_hops", "seeds_corn",
                     "seeds_sunflower", "seeds_red_cabbage", "seeds_eggplant", "seeds_pumpkin", "seeds_bok_choy", "seeds_yam",
                     "seeds_cranberry", "seeds_fairy", "seeds_amaranth", "seeds_grape", "seeds_artichoke", "object_745" })
            Assert.NotNull(calendar.FindCrop(id));
        // Strawberry: 1 1 2 2 2/spring/36/400/4/0/true 1 1 0 .02 (row 6 is Rhubarb).
        var strawberry = Seed("object_745");
        Assert.Equal(36, strawberry.row);
        Assert.Equal(4, strawberry.regrow);
        Assert.Equal(0.02, strawberry.extraChance);
        Assert.Equal(new[] { 1, 1, 2, 2, 2 }, strawberry.phases);
        Assert.Equal(0.2, Seed("seeds_potato").extraChance);
        Assert.Equal(3, Seed("seeds_blueberry").minHarvest);
        Assert.Equal(new[] { "summer", "fall" }, Seed("seeds_corn").Seasons);
        Assert.Equal(1, Seed("seeds_wheat").method);
        Assert.Equal(1, Seed("seeds_amaranth").method);
        Assert.True(Seed("seeds_green_bean").raised);
        Assert.True(Seed("seeds_hops").raised);
        Assert.True(Seed("seeds_grape").raised);
        Assert.Equal(15, Seed("seeds_tulip").tints.Length);
        Assert.Equal(new[] { "spring", "summer", "fall" }, Seed("object_499").Seasons);
    }

    [Fact]
    public void SpeedIncreasesFollowApplySpeedIncreasesAndNewDay()
    {
        int[] bean = { 1, 1, 1, 3, 4 };
        // Hyper Speed-Gro + Agriculturist: 5 days off -> 1 -1 0 2 3, and the phases at or below 0
        // are skipped without a night: 6 nights.
        var phases = CropMath.SpeedUpPhases(bean, 0.33f + 0.1f);
        Assert.Equal(new[] { 1, -1, 0, 2, 3 }, phases);
        Assert.Equal(6, CropMath.EffectiveDays(phases));
        Assert.Equal(6, CropMath.EffectiveDays(CropMath.PhasesFor(bean, 6)));
        // Speed-Gro (0.1) on Cauliflower: ceil(1.2) = 2 days off -> 1 1 3 4 1.
        int[] cauliflower = { 1, 2, 4, 4, 1 };
        Assert.Equal(new[] { 1, 1, 3, 4, 1 }, CropMath.SpeedUpPhases(cauliflower, 0.1f));
        // Put on a cauliflower 5 nights in (phase 2, day 2): one night ends phase 2 (3 - 2), then
        // 4 + 1: 6 nights left of the new 10.
        Assert.Equal((10, 4), CropMath.SpeedUpGrowingCrop(cauliflower, 12, 5, 0.1f));
        // A crop already grown stays grown.
        Assert.Equal((10, 10), CropMath.SpeedUpGrowingCrop(cauliflower, 12, 12, 0.1f));
    }

    [Fact]
    public void MixedSeedsAndHarvestCountsFollowTheOriginal()
    {
        var random = new Random(7);
        for (int i = 0; i < 500; i++)
        {
            Assert.Contains(CropMath.MixedSeedIndex("spring", random), new[] { 472, 474, 475 });
            Assert.Contains(CropMath.MixedSeedIndex("summer", random), new[] { 487, 483, 482, 484 });
            Assert.InRange(CropMath.MixedSeedIndex("fall", random), 487, 490);
            Assert.Contains(CropMath.MixedSeedIndex("winter", random), new[] { 472, 474, 475, 487, 483, 482, 484, 488, 489, 490 });
        }
        var calendar = Calendar();
        var blueberry = calendar.FindCrop("seeds_blueberry");
        var amaranth = calendar.FindCrop("seeds_amaranth");
        var potato = calendar.FindCrop("seeds_potato");
        int extraPotatoes = 0;
        for (int seed = 0; seed < 2000; seed++)
        {
            Assert.True(CropMath.HarvestCount(blueberry, 0, 0, new Random(seed)) >= 3);
            // Scythe crops never double: no luck roll.
            Assert.Equal(1, CropMath.HarvestCount(amaranth, 10, 0.1, new Random(seed)));
            extraPotatoes += CropMath.HarvestCount(potato, 0, 0, new Random(seed)) - 1;
        }
        // 20% chance of each extra potato (geometric): about 0.25 a harvest.
        Assert.InRange(extraPotatoes / 2000.0, 0.18, 0.32);
        // The luck roll that doubles a hand-picked crop is reported (the client plays "dwoop").
        Assert.Equal(2, CropMath.HarvestCount(calendar.FindCrop("seeds_parsnip"), 0, 1200, new Random(1), out bool doubled));
        Assert.True(doubled);
        Assert.Equal(1, CropMath.HarvestCount(amaranth, 0, 1200, new Random(1), out doubled));
        Assert.False(doubled);
    }

    [Fact]
    public void ObjectIdSeedsAreTheSameCropsAsTheNamedSeeds()
    {
        var calendar = Calendar();
        // Seed Maker output and any unnamed object id: "object_472" is Parsnip Seeds (seedIcon 472).
        Assert.Same(calendar.FindCrop("seeds_parsnip"), calendar.FindCrop("object_472"));
        Assert.Same(calendar.FindCrop("seeds_tomato"), calendar.FindCrop("object_480"));
        Assert.Same(calendar.FindCrop("object_433"), calendar.FindCrop("object_433"));
        Assert.Same(calendar.FindCrop("seeds_parsnip"), calendar.FindCropByHarvest("parsnip"));
        Assert.Same(calendar.FindCrop("seeds_parsnip"), calendar.FindCropByHarvest("object_24"));
        Assert.Null(calendar.FindCrop("object_24"));
        Assert.Null(calendar.FindCrop("object_x"));
    }

    [Fact]
    public Task AnObjectIdSeedPlantsAndTheHarvestSaysWhetherItDoubled() => Run("objseed", async (factory, client, userId) =>
    {
        (await client.PostAsJsonAsync("/api/game/farm/soil", new FarmSoilRequest(Guid.NewGuid(), 6, 5, false))).EnsureSuccessStatusCode();
        await Edit(factory, userId, state => Give(state, "object_472", 1));
        int slot = Bag(factory, userId).First(s => s.ItemId == "object_472").Slot;
        var planted = await client.PostAsJsonAsync("/api/game/farm/plant", new PlantFarmCropRequest(Guid.NewGuid(), 6, 5, slot, "object_472"));
        Assert.True(planted.IsSuccessStatusCode, await planted.Content.ReadAsStringAsync());
        var crop = Assert.Single((await Farm(client)).Crops);
        Assert.Equal("parsnip", crop.HarvestItemId);
        Assert.Equal(4, crop.DaysToGrow);
        await AddCrop(factory, new FarmCropState
        {
            UserId = userId, TileX = 7, TileY = 5, SeedItemId = "seeds_parsnip", HarvestItemId = "parsnip",
            DaysToGrow = 4, GrowthDays = 4, ReadyGameDay = 1, ReadyUtc = DateTime.UtcNow.AddDays(-1)
        });
        var harvest = await client.PostAsJsonAsync("/api/game/farm/harvest", new HarvestFarmCropRequest(Guid.NewGuid(), 7, 5));
        Assert.True(harvest.IsSuccessStatusCode, await harvest.Content.ReadAsStringAsync());
        var body = await harvest.Content.ReadFromJsonAsync<JsonElement>();
        // Daily luck / 1200 + 0.0001: almost never doubled, but always reported on a harvest.
        Assert.Contains(body.GetProperty("harvestDoubled").ValueKind, new[] { JsonValueKind.True, JsonValueKind.False });
    });

    private static async Task<(HttpClient Client, Guid UserId)> SignIn(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, string prefix)
    {
        var client = factory.CreateClient();
        string name = prefix + Guid.NewGuid().ToString("N")[..8];
        var registration = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(name, name + "@example.com", "Password123!", "Password123!"));
        registration.EnsureSuccessStatusCode();
        var account = await registration.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            account.GetProperty("token").GetString());
        await client.GetFromJsonAsync<JsonElement>("/api/game/state");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDb>();
        Guid userId = await db.Users.Where(u => u.Username == name).Select(u => u.Id).SingleAsync();
        return (client, userId);
    }

    private static async Task Edit(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, Guid userId,
        Action<PlayerState> change)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDb>();
        var state = await db.PlayerStates.SingleAsync(s => s.UserId == userId);
        change(state);
        state.Version++;
        await db.SaveChangesAsync();
    }

    /// <summary>Puts the item in a slot counted from the bag's end (the starter bag can be full).</summary>
    private static void Give(PlayerState state, string itemId, int amount, int fromEnd = 0)
    {
        var inventory = JsonSerializer.Deserialize<List<StackEntry>>(state.InventoryJson)!;
        int slot = state.BagSize - 1 - fromEnd;
        inventory.RemoveAll(s => s.Slot == slot);
        inventory.Add(new StackEntry { Slot = slot, ItemId = itemId, Amount = amount });
        state.InventoryJson = JsonSerializer.Serialize(inventory);
    }

    private static List<StackEntry> Bag(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, Guid userId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDb>();
        return JsonSerializer.Deserialize<List<StackEntry>>(db.PlayerStates.AsNoTracking().Single(s => s.UserId == userId).InventoryJson)!;
    }

    private static async Task AddCrop(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, FarmCropState crop)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDb>();
        db.FarmCropStates.Add(crop);
        await db.SaveChangesAsync();
    }

    private static async Task Run(string name, Func<Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>, HttpClient, Guid, Task> body)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-crop-" + name + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "crop.db"), TestSecret);
            var (client, userId) = await SignIn(factory, "crop_");
            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(6.5f, -5.5f, 0, -1, "Farm"))).EnsureSuccessStatusCode();
            await body(factory, client, userId);
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { }
        }
    }

    private static async Task<FarmCropListResponse> Farm(HttpClient client) =>
        (await client.GetFromJsonAsync<FarmCropListResponse>("/api/game/farm/crops"))!;

    [Fact]
    public Task ShopFertilizerWorksAndFollowsThePlantRules() => Run("fert", async (factory, client, userId) =>
    {
        (await client.PostAsJsonAsync("/api/game/farm/soil", new FarmSoilRequest(Guid.NewGuid(), 6, 5, false))).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/game/farm/soil", new FarmSoilRequest(Guid.NewGuid(), 7, 5, false))).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/game/farm/soil", new FarmSoilRequest(Guid.NewGuid(), 5, 5, false))).EnsureSuccessStatusCode();
        await Edit(factory, userId, state =>
        {
            Give(state, "basic_fertilizer", 2);
            Give(state, "object_370", 1, 1);
        });
        // Pierre's "basic_fertilizer" is Basic Fertilizer (368): it goes on a fresh seed.
        await AddCrop(factory, new FarmCropState
        {
            UserId = userId, TileX = 6, TileY = 5, SeedItemId = "seeds_parsnip", HarvestItemId = "parsnip",
            DaysToGrow = 4, GrowthDays = 0, ReadyGameDay = 5, ReadyUtc = DateTime.UtcNow.AddDays(1)
        });
        var onSeed = await client.PostAsJsonAsync("/api/game/farm/fertilize", new FertilizeRequest(Guid.NewGuid(), 6, 5, "basic_fertilizer"));
        Assert.True(onSeed.IsSuccessStatusCode, await onSeed.Content.ReadAsStringAsync());
        // Not on a crop that has come up (currentPhase 1)...
        await AddCrop(factory, new FarmCropState
        {
            UserId = userId, TileX = 7, TileY = 5, SeedItemId = "seeds_parsnip", HarvestItemId = "parsnip",
            DaysToGrow = 4, GrowthDays = 1, ReadyGameDay = 4, ReadyUtc = DateTime.UtcNow.AddDays(1)
        });
        var sprouted = await client.PostAsJsonAsync("/api/game/farm/fertilize", new FertilizeRequest(Guid.NewGuid(), 7, 5, "basic_fertilizer"));
        Assert.False(sprouted.IsSuccessStatusCode);
        // ...but retaining soil goes on any crop.
        var soil = await client.PostAsJsonAsync("/api/game/farm/fertilize", new FertilizeRequest(Guid.NewGuid(), 7, 5, "object_370"));
        Assert.True(soil.IsSuccessStatusCode, await soil.Content.ReadAsStringAsync());
        var farm = await Farm(client);
        Assert.Contains(farm.Soil, tile => tile.TileX == 6 && tile.Fertilizer == "object_368");
        Assert.Contains(farm.Soil, tile => tile.TileX == 7 && tile.Fertilizer == "object_370");
        Assert.Equal(1, Bag(factory, userId).Where(s => s.ItemId == "basic_fertilizer").Sum(s => s.Amount));
    });

    [Fact]
    public Task EveryShopSeedPlantsInItsSeasonOnly() => Run("plant", async (factory, client, userId) =>
    {
        (await client.PostAsJsonAsync("/api/game/farm/soil", new FarmSoilRequest(Guid.NewGuid(), 6, 5, false))).EnsureSuccessStatusCode();
        await Edit(factory, userId, state => { Give(state, "seeds_tomato", 1); Give(state, "seeds_garlic", 1, 1); });
        int Slot(string id) => Bag(factory, userId).First(s => s.ItemId == id).Slot;
        var tomato = await client.PostAsJsonAsync("/api/game/farm/plant", new PlantFarmCropRequest(Guid.NewGuid(), 6, 5, Slot("seeds_tomato"), "seeds_tomato"));
        Assert.False(tomato.IsSuccessStatusCode);
        Assert.Contains("mùa hạ", await tomato.Content.ReadAsStringAsync());
        var garlic = await client.PostAsJsonAsync("/api/game/farm/plant", new PlantFarmCropRequest(Guid.NewGuid(), 6, 5, Slot("seeds_garlic"), "seeds_garlic"));
        Assert.True(garlic.IsSuccessStatusCode, await garlic.Content.ReadAsStringAsync());
        var crop = Assert.Single((await Farm(client)).Crops);
        Assert.Equal("object_248", crop.HarvestItemId);
        Assert.Equal(4, crop.DaysToGrow);
    });

    [Fact]
    public Task HarvestGivesTheExtraCropsAndClearingADeadCropKeepsTheSoil() => Run("harvest", async (factory, client, userId) =>
    {
        // A silver first berry takes a slot of its own: without room the other two land on the ground.
        await Edit(factory, userId, state => state.BagSize = 36);
        // Blueberry: 3 berries a harvest (min = max = 3), regrows in 4 days.
        await AddCrop(factory, new FarmCropState
        {
            UserId = userId, TileX = 6, TileY = 5, SeedItemId = "seeds_blueberry", HarvestItemId = "object_258",
            DaysToGrow = 13, GrowthDays = 13, RegrowDays = 4, ReadyGameDay = 1, ReadyUtc = DateTime.UtcNow.AddDays(-1)
        });
        await AddCrop(factory, new FarmCropState
        {
            UserId = userId, TileX = 7, TileY = 5, SeedItemId = "seeds_parsnip", HarvestItemId = "parsnip",
            DaysToGrow = 4, GrowthDays = 1, ReadyGameDay = 4, ReadyUtc = DateTime.UtcNow.AddDays(1), IsDead = true
        });
        var harvest = await client.PostAsJsonAsync("/api/game/farm/harvest", new HarvestFarmCropRequest(Guid.NewGuid(), 6, 5));
        Assert.True(harvest.IsSuccessStatusCode, await harvest.Content.ReadAsStringAsync());
        int berries = Bag(factory, userId).Where(s => s.ItemId.StartsWith("object_258", StringComparison.Ordinal)).Sum(s => s.Amount);
        Assert.True(berries >= 3, "berries: " + berries);
        (await client.PostAsJsonAsync("/api/game/farm/harvest", new HarvestFarmCropRequest(Guid.NewGuid(), 7, 5))).EnsureSuccessStatusCode();
        var farm = await Farm(client);
        Assert.DoesNotContain(farm.Crops, crop => crop.TileX == 7);
        Assert.Contains(farm.Soil, tile => tile.TileX == 7 && tile.TileY == 5);
        // A pickaxe on a growing crop destroys it and leaves the soil.
        (await client.PostAsJsonAsync("/api/game/farm/soil", new FarmSoilRequest(Guid.NewGuid(), 6, 5, true))).EnsureSuccessStatusCode();
        farm = await Farm(client);
        Assert.Empty(farm.Crops);
        Assert.Contains(farm.Soil, tile => tile.TileX == 6 && tile.TileY == 5);
    });

    [Fact]
    public Task WinterTakesTheCropsAndTheSeasonChangeTakesTheFertilizer() => Run("winter", async (factory, client, userId) =>
    {
        (await client.PostAsJsonAsync("/api/game/farm/soil", new FarmSoilRequest(Guid.NewGuid(), 5, 5, false))).EnsureSuccessStatusCode();
        await Edit(factory, userId, state =>
        {
            state.GameDay = 84; // Fall 28
            var progress = System.Text.Json.Nodes.JsonNode.Parse(state.ProgressJson)!.AsObject();
            foreach (var tile in progress["FarmSoil"]!.AsObject())
                tile.Value!["Fertilizer"] = "object_370";
            state.ProgressJson = progress.ToJsonString();
        });
        await AddCrop(factory, new FarmCropState
        {
            UserId = userId, TileX = 6, TileY = 5, SeedItemId = "seeds_pumpkin", HarvestItemId = "object_276",
            DaysToGrow = 13, GrowthDays = 13, ReadyGameDay = 84, ReadyUtc = DateTime.UtcNow.AddDays(-1)
        });
        var advance = await client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), 85));
        Assert.True(advance.IsSuccessStatusCode, await advance.Content.ReadAsStringAsync());
        var farm = await Farm(client);
        Assert.Empty(farm.Crops);
        Assert.All(farm.Soil, tile => Assert.Null(tile.Fertilizer));
    });
}
