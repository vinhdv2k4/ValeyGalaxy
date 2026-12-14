using System.Net.Http.Headers;
using Microsoft.AspNetCore.Mvc.Testing;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

[Collection("Database")]
public sealed class GiantCropCrowTests
{
    private static FarmCropState Crop(int x, int y, string harvest = "cauliflower", int growth = 12) =>
        new() { TileX = x, TileY = y, HarvestItemId = harvest, SeedItemId = "seeds_" + harvest,
            DaysToGrow = 12, GrowthDays = growth, IsWatered = true };

    private static List<FarmCropState> Square(int left, int top, string harvest = "cauliflower")
    {
        var crops = new List<FarmCropState>();
        for (int y = top; y < top + 3; y++)
        for (int x = left; x < left + 3; x++)
            crops.Add(Crop(x, y, harvest));
        return crops;
    }

    [Fact]
    public void NineGrownCropsMergeIntoOneGiantCropOnlyWhenTheRollIsUnderOnePercent()
    {
        var crops = Square(10, 20);
        var none = FarmPestRules.FormGiantCrops(crops, _ => true, (_, _) => 0.01);
        Assert.Empty(none);
        var formed = FarmPestRules.FormGiantCrops(crops, _ => true, (x, y) => x == 11 && y == 21 ? 0.005 : 0.5);
        var (giant, merged) = Assert.Single(formed);
        Assert.Equal((10, 20), (giant.X, giant.Y));
        Assert.Equal(3f, giant.Health);
        Assert.Equal(9, merged.Count);
    }

    [Fact]
    public void ASquareWithAnotherCropOrAGapDoesNotMerge()
    {
        var crops = Square(0, 0, "object_254");
        crops[8] = Crop(2, 2, "object_276");
        Assert.Empty(FarmPestRules.FormGiantCrops(crops, _ => true, (_, _) => 0));
        var parsnips = Square(0, 0, "parsnip");
        Assert.Empty(FarmPestRules.FormGiantCrops(parsnips, _ => true, (_, _) => 0));
        var gap = Square(0, 0);
        gap.RemoveAt(4);
        Assert.Empty(FarmPestRules.FormGiantCrops(gap, _ => true, (_, _) => 0));
    }

    [Fact]
    public void GiantCropDropsFifteenToTwentyOne()
    {
        for (int x = 0; x < 50; x++)
            Assert.InRange(FarmPestRules.GiantCropDrop(new GiantCropState(Guid.NewGuid(), "cauliflower", x, x * 3)), 15, 21);
    }

    [Fact]
    public void CrowsNeedSixteenCropsAndScarecrowsProtectTheirRadius()
    {
        var few = Enumerable.Range(0, 15).Select(i => Crop(i, 0)).ToList();
        for (int seed = 0; seed < 50; seed++)
            Assert.Empty(FarmPestRules.AddCrows(few, 0, [], _ => true, new Random(seed)).Eaten);

        var field = Enumerable.Range(0, 64).Select(i => Crop(i % 8, i / 8)).ToList();
        int eatenTotal = 0, max = 0;
        for (int seed = 0; seed < 200; seed++)
        {
            var (eaten, scared) = FarmPestRules.AddCrows(field, 0, [], _ => true, new Random(seed));
            Assert.Empty(scared);
            max = Math.Max(max, eaten.Count);
            eatenTotal += eaten.Count;
        }
        Assert.InRange(max, 1, 4);
        Assert.True(eatenTotal > 0);

        // A scarecrow on map tile (4, 5) stands at crop row 4: every crop of the 8x8 field is within 9.
        var scarecrow = new PlacedObject(Guid.NewGuid(), "big_craftable_8", "Farm", 4, 5);
        int scaredTotal = 0;
        for (int seed = 0; seed < 200; seed++)
        {
            var (eaten, scared) = FarmPestRules.AddCrows(field, 0, [scarecrow], _ => true, new Random(seed));
            Assert.Empty(eaten);
            Assert.All(scared, id => Assert.Equal(scarecrow.Id, id));
            scaredTotal += scared.Count;
        }
        Assert.Equal(eatenTotal, scaredTotal);

        // Crops still in their first two phases are never eaten.
        for (int seed = 0; seed < 50; seed++)
            Assert.Empty(FarmPestRules.AddCrows(field, 0, [], _ => false, new Random(seed)).Eaten);
    }

    [Fact]
    public void ScarecrowRadiiAndPhasesFollowTheOriginal()
    {
        Assert.Equal(9, FarmPestRules.ScarecrowRadius("big_craftable_8"));
        Assert.Equal(17, FarmPestRules.ScarecrowRadius("big_craftable_167"));
        Assert.True(FarmPestRules.IsScarecrow("big_craftable_110"));
        Assert.False(FarmPestRules.IsScarecrow("big_craftable_9"));
        // Cauliflower 1 2 4 4 1: past its second phase after three days.
        var crop = Crop(0, 0, growth: 2);
        Assert.False(FarmPestRules.PastSecondPhase(crop, 2, [1, 2, 4, 4, 1]));
        Assert.True(FarmPestRules.PastSecondPhase(crop, 3, [1, 2, 4, 4, 1]));
    }

    private static async Task<HttpClient> Start(WebApplicationFactory<Program> factory, string username)
    {
        var client = factory.CreateClient();
        using var registration = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(username, username + "@example.com", "Password123!", "Password123!"));
        registration.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            (await registration.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
        (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
        return client;
    }

    private static async Task Edit(WebApplicationFactory<Program> factory, string username, Action<PlayerState, PlayerProgress> edit)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDb>();
        var user = await db.Users.SingleAsync(u => u.Username == username);
        var state = await db.PlayerStates.SingleAsync(s => s.UserId == user.Id);
        var progress = PlayerProgress.FromJson(state.ProgressJson);
        edit(state, progress);
        state.ProgressJson = JsonSerializer.Serialize(progress);
        await db.SaveChangesAsync();
    }

    private static async Task Run(string name, Func<WebApplicationFactory<Program>, Task> body)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-" + name + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "pests.db"),
                "GiantCropTestsSecret_2026_LongEnoughToSign");
            await body(factory);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AxeChopsAGiantCropAndWhatDoesNotFitFallsOnTheGround(bool fullBag) => Run("giant-crop", async factory =>
    {
        const string username = "giantcroptester";
        var client = await Start(factory, username);
        var giant = new GiantCropState(Guid.NewGuid(), "cauliflower", 60, 20);
        await Edit(factory, username, (state, progress) =>
        {
            progress.FarmPests.GiantCrops.Add(giant);
            state.BagSize = 12;
            if (fullBag)
                state.InventoryJson = JsonSerializer.Serialize(Enumerable.Range(0, 12).Select(slot =>
                    new StackEntry { Slot = slot, ItemId = slot == 0 ? "axe" : "wood", Amount = slot == 0 ? 1 : 999 }).ToList());
        });
        (await client.PostAsJsonAsync("/api/world/presence/sync",
            new { location = "Farm", x = 61.5f, y = -23.5f, facingX = 0, facingY = 1 })).EnsureSuccessStatusCode();
        // The basic axe takes 0 / 2 + 1 = 1 of its 3 health per swing.
        GameSnapshot? snapshot = null;
        for (int swing = 0; swing < 3; swing++)
        {
            using var chop = await client.PostAsJsonAsync("/api/game/farm/giant-crop/chop",
                new GiantCropChopRequest(Guid.NewGuid(), giant.Id.ToString()));
            Assert.True(chop.IsSuccessStatusCode, await chop.Content.ReadAsStringAsync());
            snapshot = await chop.Content.ReadFromJsonAsync<GameSnapshot>();
            Assert.Equal(swing < 2 ? 1 : 0, snapshot!.FarmPests!.GiantCrops.Length);
        }
        int drop = FarmPestRules.GiantCropDrop(giant);
        int bag = snapshot!.Inventory.Where(s => s.ItemId.StartsWith("cauliflower", StringComparison.Ordinal)).Sum(s => s.Amount);
        int ground = snapshot.FruitTreeDrops
            .Where(d => d.Location == "Farm" && d.X == 61 && d.Y == 22 && d.ItemId == "cauliflower").Sum(d => d.Amount);
        Assert.Equal(drop, bag + ground);
        Assert.Equal(fullBag ? 0 : drop, bag);
    });

    [Fact]
    public Task ScarecrowKeepsItsCountWhenPickedUpAndPutDown() => Run("scarecrow", async factory =>
    {
        const string username = "scarecrowtester";
        var client = await Start(factory, username);
        var placed = new PlacedObject(Guid.NewGuid(), "big_craftable_8", "Farm", 70, 30);
        await Edit(factory, username, (state, progress) =>
        {
            progress.PlacedObjects.Add(placed);
            progress.FarmPests.ScarecrowCrows[placed.Id] = 5;
            state.BagSize = 36;
        });
        (await client.PostAsJsonAsync("/api/world/presence/sync",
            new { location = "Farm", x = 70.5f, y = -28.5f, facingX = 0, facingY = 1 })).EnsureSuccessStatusCode();
        using var pickup = await client.PostAsJsonAsync("/api/game/objects/pickup",
            new ObjectActionRequest(Guid.NewGuid(), placed.Id.ToString(), null, 600));
        Assert.True(pickup.IsSuccessStatusCode, await pickup.Content.ReadAsStringAsync());
        using var place = await client.PostAsJsonAsync("/api/game/objects/place",
            new PlaceObjectRequest(Guid.NewGuid(), "big_craftable_8", "Farm", 71, 30));
        Assert.True(place.IsSuccessStatusCode, await place.Content.ReadAsStringAsync());
        var snapshot = (await place.Content.ReadFromJsonAsync<GameSnapshot>())!;
        var again = Assert.Single(snapshot.PlacedObjects, item => item.ItemId == "big_craftable_8");
        Assert.Equal(5, Assert.Single(snapshot.FarmPests!.Scarecrows, entry => entry.ObjectId == again.Id).Crows);
    });

    [Fact]
    public Task AllEightRarecrowsBringTheLetterThatTeachesTheDeluxeScarecrow() => Run("rarecrow", async factory =>
    {
        const string username = "rarecrowtester";
        var client = await Start(factory, username);
        string[] rarecrows = ["big_craftable_110", "big_craftable_113", "big_craftable_126", "big_craftable_136",
            "big_craftable_137", "big_craftable_138", "big_craftable_139", "big_craftable_140"];
        await Edit(factory, username, (state, progress) =>
        {
            state.BagSize = 36;
            state.InventoryJson = JsonSerializer.Serialize(rarecrows
                .Select((id, slot) => new StackEntry { Slot = slot, ItemId = id, Amount = 1 }).ToList());
        });
        GameSnapshot snapshot = (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
        for (int day = 2; day <= 20 && !snapshot.FarmPests!.RarecrowLetter; day++)
        {
            (await client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day)))
                .EnsureSuccessStatusCode();
            snapshot = (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
        }
        Assert.True(snapshot.FarmPests!.RarecrowLetter);
        Assert.DoesNotContain("Deluxe Scarecrow", snapshot.LearnedShopRecipes);
        using var read = await client.PostAsJsonAsync("/api/game/farm/rarecrow-letter/read",
            new RarecrowLetterRequest(Guid.NewGuid()));
        Assert.True(read.IsSuccessStatusCode, await read.Content.ReadAsStringAsync());
        snapshot = (await read.Content.ReadFromJsonAsync<GameSnapshot>())!;
        Assert.False(snapshot.FarmPests!.RarecrowLetter);
        Assert.Contains("Deluxe Scarecrow", snapshot.LearnedShopRecipes);
    });

    [Fact]
    public Task DwarfSellsRarecrowSix() => Run("dwarf", async factory =>
    {
        var client = await Start(factory, "dwarfshoptester");
        // The Dwarf trades only once his language is understood (museum reward).
        await Edit(factory, "dwarfshoptester", (_, progress) => progress.Milestones.Seen.Add("canUnderstandDwarves"));
        var offers = (await client.GetFromJsonAsync<ShopOfferList>("/api/game/shop/Dwarf"))!;
        Assert.Contains(offers.Offers, offer => offer.ItemId == "big_craftable_138" && offer.Price == 2500);
    });
}
