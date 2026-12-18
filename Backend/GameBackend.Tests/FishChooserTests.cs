using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

/// <summary>GameLocation.getFish on the server: location, season, time, weather, level, legendaries, trash, mines.</summary>
[Collection("Database")]
public sealed class FishChooserTests
{
    private const int Spring = 0, Summer = 1, Fall = 2, Winter = 3;

    private static FishChoiceContext Context(string location, int season = Spring, int time = 1000, bool rain = false,
        int level = 10, int depth = 5, int playerX = 10, int playerY = 50, int bobberX = 40, int bobberY = 40,
        string[]? caught = null, string? bait = null, string? tackle = null, int rod = FishingGear.Iridium) =>
        new(location, bobberX, bobberY, playerX, playerY, depth, time, season, rain, level, rod, bait, tackle,
            caught ?? ["145"], new HashSet<string>());

    /// <summary>Every item that can bite in 3000 seeded casts.</summary>
    private static HashSet<string> Catches(FishChoiceContext context, int casts = 3000)
    {
        var random = new SeededRandomSource(1234);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < casts; i++) seen.Add(FishChooser.Choose(context, random, _ => true).ItemId);
        return seen;
    }

    private static FishChoice Fixed(FishChoiceContext context, double roll) =>
        FishChooser.Choose(context, new FixedRandom(roll), _ => true);

    [Fact]
    public void FishFollowTheirWaterAndSeason()
    {
        for (int season = 0; season < 4; season++)
            Assert.DoesNotContain("fish_131", Catches(Context("Town", season))); // Sardine is an ocean fish
        Assert.Contains("fish_131", Catches(Context("Beach", Spring)));
        var winterOcean = Catches(Context("Beach", Winter, time: 1300));
        Assert.DoesNotContain("fish_128", winterOcean); // Pufferfish: summer
        Assert.DoesNotContain("fish_149", winterOcean); // Octopus: summer
        Assert.Contains("fish_147", winterOcean);       // Herring: spring and winter
        Assert.Contains("fish_128", Catches(Context("Beach", Summer, time: 1300)));
        Assert.DoesNotContain("fish_698", Catches(Context("Town", Summer))); // Sturgeon lives in the mountain lake
        Assert.Contains("fish_698", Catches(Context("Mountain", Summer)));
    }

    [Fact]
    public void ForestPondAndRiverAreSeparateZones()
    {
        var pond = Catches(Context("Forest", Winter, time: 2300, playerX: 40, playerY: 30));
        var river = Catches(Context("Forest", Winter, time: 2300, playerX: 70, playerY: 60));
        Assert.Contains("fish_269", pond);          // Midnight Carp: the pond
        Assert.DoesNotContain("fish_269", river);
        Assert.Contains("fish_132", river);         // Bream: the river
        Assert.DoesNotContain("fish_132", pond);
    }

    [Fact]
    public void FishOnlyBiteInTheirHours()
    {
        Assert.DoesNotContain("fish_132", Catches(Context("Town", Spring, time: 1000))); // Bream: 18:00-2:00
        Assert.Contains("fish_132", Catches(Context("Town", Spring, time: 2000)));
    }

    [Fact]
    public void RainFishNeedRainAndSunFishNeedSun()
    {
        var sunny = Catches(Context("Town", Spring, time: 1000));
        var rainy = Catches(Context("Town", Spring, time: 1000, rain: true));
        Assert.DoesNotContain("fish_143", sunny);   // Catfish
        Assert.DoesNotContain("fish_706", sunny);   // Shad
        Assert.Contains("fish_143", rainy);
        Assert.Contains("fish_706", rainy);
        Assert.Contains("fish_145", sunny);         // Sunfish
        Assert.DoesNotContain("fish_145", rainy);
    }

    [Fact]
    public void MinimumFishingLevelAndTrainingRodGateFish()
    {
        Assert.DoesNotContain("fish_165", Catches(Context("Desert", level: 3))); // Scorpion Carp: level 4
        Assert.Contains("fish_165", Catches(Context("Desert", level: 6)));
        // The Training Rod only hooks fish below difficulty 50.
        var training = Catches(Context("Beach", Summer, time: 1300, rod: FishingGear.Training));
        Assert.DoesNotContain("fish_128", training);
        Assert.DoesNotContain("fish_130", training);
    }

    [Fact]
    public void LegendariesBiteOnceAndOnlyWhereAndWhenTheyLive()
    {
        var crimson = Context("Beach", Summer, playerX: 85, level: 5, depth: 3);
        Assert.Equal("fish_159", Fixed(crimson, 0).ItemId);
        Assert.False(Fixed(crimson, 0).Pulled);
        Assert.NotEqual("fish_159", Fixed(crimson with { FishCaught = ["145", "159"] }, 0).ItemId);
        Assert.NotEqual("fish_159", Fixed(crimson with { Season = Fall }, 0).ItemId);
        Assert.NotEqual("fish_159", Fixed(crimson with { FishingLevel = 4 }, 0).ItemId);
        Assert.NotEqual("fish_159", Fixed(crimson with { PlayerX = 80 }, 0).ItemId);
        Assert.NotEqual("fish_159", Fixed(crimson with { WaterDepth = 2 }, 0).ItemId);
        // Magic Bait lifts the season rule.
        Assert.Equal("fish_159", Fixed(crimson with { Season = Fall, Bait = FishChooser.MagicBait }, 0).ItemId);

        Assert.Equal("fish_160", Fixed(Context("Town", Fall, playerY: 10, level: 3), 0).ItemId);           // Angler
        Assert.NotEqual("fish_160", Fixed(Context("Town", Fall, playerY: 20, level: 3), 0).ItemId);
        var legend = Context("Mountain", Spring, rain: true, level: 10, depth: 4);
        Assert.Equal("fish_163", Fixed(legend, 0).ItemId);
        Assert.NotEqual("fish_163", Fixed(legend with { Raining = false }, 0).ItemId);
        Assert.NotEqual("fish_163", Fixed(legend with { FishingLevel = 9 }, 0).ItemId);
        var glacier = Context("Forest", Winter, playerX: 58, playerY: 87, level: 6, depth: 3);
        Assert.Equal("fish_775", Fixed(glacier, 0).ItemId);
        Assert.NotEqual("fish_775", Fixed(glacier with { PlayerX = 57 }, 0).ItemId);
        Assert.Equal("fish_682", Fixed(Context("Sewer", level: 0), 0).ItemId);                           // Mutant Carp
        Assert.NotEqual("fish_682", Fixed(Context("Sewer", caught: ["145", "682"]), 0).ItemId);
    }

    [Fact]
    public void NothingBitingGivesTrashExceptTheFirstCatch()
    {
        var farm = Context("Farm");
        var trash = Enumerable.Range(167, 6).Select(ObjectItemIds.ForIndex).ToHashSet();
        var random = new SeededRandomSource(7);
        for (int i = 0; i < 50; i++)
        {
            var choice = FishChooser.Choose(farm, random, _ => true);
            Assert.Contains(choice.ItemId, trash);
            Assert.True(choice.Pulled);
        }
        // A roll no fish passes (chances stop at 0.9): trash too.
        Assert.Contains(Fixed(Context("Town", bobberX: 50), 0.999).ItemId, trash);
        // Farmer.fishCaught is empty: the first catch is a Sunfish.
        var first = FishChooser.Choose(farm with { FishCaught = [] }, random, _ => true);
        Assert.Equal(("fish_145", false), (first.ItemId, first.Pulled));
        // Seaweed comes up without the bobber bar.
        Assert.False(FishChooser.IsBobberBarCatch(152));
        Assert.True(FishChooser.IsBobberBarCatch(131));
    }

    [Fact]
    public void MineFloorsHaveTheirOwnFish()
    {
        Assert.Equal("fish_158", Fixed(Context("20"), 0).ItemId);  // Stonefish
        Assert.Equal("fish_161", Fixed(Context("60"), 0).ItemId);  // Ice Pip
        Assert.Equal("fish_162", Fixed(Context("100"), 0).ItemId); // Lava Eel
        var lava = Fixed(Context("100"), 0.999);
        Assert.True(lava.Pulled);
        Assert.Contains(lava.ItemId, Enumerable.Range(167, 6).Select(ObjectItemIds.ForIndex));
        var upper = Catches(Context("20", level: 0, depth: 0));
        Assert.Contains("fish_156", upper);     // Ghostfish from the mine's lists
        Assert.DoesNotContain("fish_161", upper);
        Assert.DoesNotContain("fish_131", upper);
    }

    [Fact]
    public void ItemsMissingFromTheCatalogAreNeverOffered()
    {
        var context = Context("Desert", level: 6);
        var random = new SeededRandomSource(3);
        for (int i = 0; i < 500; i++)
            Assert.NotEqual("fish_165", FishChooser.Choose(context, random, id => id != "fish_165").ItemId);
    }

    [Fact]
    public async Task ServerPicksTheFishNearTheFarmer()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-fishpick-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "fishpick.db"),
                "FishChooserTestsSecret_2026_LongEnough!");
            using var client = factory.CreateClient();
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("riverman", "riverman@example.com", "Password123!", "Password123!"));
            register.EnsureSuccessStatusCode();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                string bag = JsonSerializer.Serialize(new[] { new StackEntry { Slot = 0, ItemId = "fishing_rod", Amount = 1 } });
                await db.PlayerStates.ExecuteUpdateAsync(setters => setters.SetProperty(s => s.InventoryJson, bag));
            }
            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(20.5f, -20.5f, 0, 1, "Farm"))).EnsureSuccessStatusCode();

            // A bobber far from the farmer, or on another map, is refused.
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/game/fish/start",
                new StartFishingRequest("Farm", 60, 60, 3, 600))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/game/fish/start",
                new StartFishingRequest("Beach", 20, 23, 3, 600))).StatusCode);

            // The standard Farm has no fish lists; the very first catch is still a Sunfish.
            using var start = await client.PostAsJsonAsync("/api/game/fish/start",
                new StartFishingRequest("Farm", 20, 23, 3, 600));
            Assert.True(start.IsSuccessStatusCode, await start.Content.ReadAsStringAsync());
            var attempt = (await start.Content.ReadFromJsonAsync<FishingAttemptResponse>())!;
            Assert.Equal(("fish_145", false), (attempt.FishItemId, attempt.Pulled));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }

    /// <summary>Every roll returns the same value; Next returns its lowest value.</summary>
    private sealed class FixedRandom(double roll) : IRandomSource
    {
        public double NextDouble() => roll;
        public int Next(int minInclusive, int maxExclusive) => minInclusive;
    }
}
