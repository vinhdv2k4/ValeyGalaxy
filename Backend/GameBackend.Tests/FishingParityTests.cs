using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Parity of fishing with FishingRod.cs, BobberBar.cs and GameLocation.getFish (1.5).</summary>
[Collection("Database")]
public sealed class FishingParityTests
{
    /// <summary>Next(low, high) always returns its lower bound; NextDouble a fixed value.</summary>
    private sealed class LowRandom(double value = 0.5) : IRandomSource
    {
        public double NextDouble() => value;
        public int Next(int minInclusive, int maxExclusive) => minInclusive;
    }

    private sealed class HighRandom : IRandomSource
    {
        public double NextDouble() => 0.5;
        public int Next(int minInclusive, int maxExclusive) => Math.Max(minInclusive, maxExclusive - 1);
    }

    [Fact]
    public void SizeAndQualityFollowTheClearWaterDistanceAndLevel()
    {
        // No open water: fraction 0, so the smallest size plus one and normal quality.
        Assert.Equal((13, 0), FishingGear.RollSizeAndQuality(12, 72, 0, 10, null, false, new HighRandom()));
        // Five tiles out at level 10: 1 x 6/5 x 1.1 clamps to 1, the largest size plus one, gold.
        Assert.Equal((73, 2), FishingGear.RollSizeAndQuality(12, 72, 5, 10, null, false, new HighRandom()));
        // Two tiles out at level 0: 0.4 x 1/5 x 0.9 = 0.072.
        Assert.Equal((17, 0), FishingGear.RollSizeAndQuality(12, 72, 2, 0, null, false, new LowRandom()));
        // The Quality Bobber lifts gold to iridium; the Training Rod keeps normal quality but not a smaller size.
        Assert.Equal((73, 4), FishingGear.RollSizeAndQuality(12, 72, 5, 10, FishingGear.QualityBobber, false, new HighRandom()));
        Assert.Equal((73, 0), FishingGear.RollSizeAndQuality(12, 72, 5, 10, null, true, new HighRandom()));
    }

    [Fact]
    public void PerfectCatchesLiftQualityAndExperienceFollowsTheOriginal()
    {
        Assert.Equal(0, FishingGear.QualityAfterCatch(0, true));
        Assert.Equal(2, FishingGear.QualityAfterCatch(1, true));
        Assert.Equal(4, FishingGear.QualityAfterCatch(2, true));
        Assert.Equal(1, FishingGear.QualityAfterCatch(1, false));
        // Catfish (75), silver: 6 + 25 = 31, +37 for the chest = 68, +95 when perfect = 163.
        Assert.Equal(31, FishingGear.CatchExperience(1, 75, false, false, false));
        Assert.Equal(163, FishingGear.CatchExperience(1, 75, true, true, false));
        // Legend (110): (3 + 36) x 5.
        Assert.Equal(195, FishingGear.CatchExperience(0, 110, false, false, true));
    }

    [Fact]
    public void JunkUsesBaitButNotTheTackle()
    {
        var rod = new FishingRodState
        {
            UpgradeLevel = FishingGear.Iridium,
            Bait = new StackEntry { ItemId = FishingGear.WildBait, Amount = 2 },
            Tackle = new TackleState { ItemId = FishingGear.Spinner, Uses = 3 }
        };
        FishingGear.UseForOneFish(rod, junk: true);
        Assert.Equal(1, rod.Bait!.Amount);
        Assert.Equal(3, rod.Tackle!.Uses);
        FishingGear.UseForOneFish(rod);
        Assert.Null(rod.Bait);
        Assert.Equal(4, rod.Tackle!.Uses);
        Assert.True(FishingGear.IsTackle(FishingGear.CuriosityLure));
        Assert.True(FishingGear.IsTackle(FishingGear.QualityBobber));
    }

    [Fact]
    public void ADoubleCatchCanAddWildBaitToTheChest()
    {
        var rules = new StardewFishingTreasureRules();
        var none = new HashSet<int>();
        bool sawBait = false;
        for (int seed = 0; seed < 400; seed++)
        {
            var single = rules.RollLoot(new(3, 1, 1, false, none), new SeededRandomSource(seed));
            var twice = rules.RollLoot(new(3, 1, 1, false, none, CaughtDouble: true), new SeededRandomSource(seed));
            sawBait |= twice.Any(loot => loot.Index == 774 && loot.Amount is 2 or 4);
            Assert.DoesNotContain(single, loot => loot.Index == 774 && loot.Amount is 2 or 4);
        }
        Assert.True(sawBait);
    }

    [Fact]
    public void TheFirstRailroadCatchIsTheSpaPainting()
    {
        var context = new FishChoiceContext("Railroad", 30, 40, 30, 38, 2, 900, 0, false, 3, 0, null, null,
            ["145"], []);
        var first = FishChooser.Choose(context, new LowRandom(0.99), _ => true);
        Assert.Equal(("furniture_2423", true, "gotSpaFishing"), (first.ItemId, first.Pulled, first.SetFlag));
        var later = FishChooser.Choose(context with { Flags = ["gotSpaFishing"] }, new LowRandom(0.99), _ => true);
        Assert.NotEqual("furniture_2423", later.ItemId);
    }

    [Fact]
    public async Task TheCatchKeepsQualitySizeRecordsAndExperience()
    {
        await WithFarmer(async (factory, client) =>
        {
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            Guid userId;
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                string bag = JsonSerializer.Serialize(new StackEntry[] { new() { Slot = 0, ItemId = "fishing_rod", Amount = 1 } });
                await db.PlayerStates.ExecuteUpdateAsync(s => s.SetProperty(p => p.InventoryJson, bag));
                userId = await db.PlayerStates.Select(p => p.UserId).SingleAsync();
                // A silver Catfish rolled at 40 inches, with a chest.
                var attempt = new FishingAttempt { Id = Guid.NewGuid(), UserId = userId, FishItemId = "fish_143@1",
                    Size = 40, StartedUtc = DateTime.UtcNow.AddSeconds(-6) };
                db.FishingAttempts.Add(attempt);
                db.FishingTreasures.Add(new FishingTreasure { AttemptId = attempt.Id, UserId = userId });
                await db.SaveChangesAsync();
            }
            Guid first = await LatestAttempt(factory);
            var landed = await Catch(client, new CatchFishRequest(Guid.NewGuid(), first, 30, true, true));
            Assert.Equal(("fish_143@2", 30, 2, false, 163), (landed.FishCatch!.ItemId, landed.FishCatch.Size,
                landed.FishCatch.Quality, landed.FishCatch.NewRecord, landed.FishCatch.Experience));
            Assert.Contains(landed.Inventory, s => s.ItemId == "fish_143@2");
            Assert.Equal(163, landed.SkillExperience[1]);

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                db.FishingAttempts.Add(new FishingAttempt { Id = Guid.NewGuid(), UserId = userId, FishItemId = "fish_143",
                    Size = 50, StartedUtc = DateTime.UtcNow.AddSeconds(-4) });
                await db.SaveChangesAsync();
            }
            Guid second = await LatestAttempt(factory);
            // A size larger than rolled is not believed; no chest was in this attempt, so no chest bonus.
            var record = await Catch(client, new CatchFishRequest(Guid.NewGuid(), second, 99, false, true));
            Assert.Equal(("fish_143", 50, 0, true, 28), (record.FishCatch!.ItemId, record.FishCatch.Size,
                record.FishCatch.Quality, record.FishCatch.NewRecord, record.FishCatch.Experience));
            Assert.Equal(2, record.FishCaught.Single(c => c.ItemId == "143").Amount);
        });
    }

    [Fact]
    public async Task ALegendaryCatchIsAnnouncedToTheWholeWorld()
    {
        await WithFarmer(async (factory, client) =>
        {
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                string bag = JsonSerializer.Serialize(new StackEntry[] { new() { Slot = 0, ItemId = "fishing_rod", Amount = 1 } });
                await db.PlayerStates.ExecuteUpdateAsync(s => s.SetProperty(p => p.InventoryJson, bag));
                Guid userId = await db.PlayerStates.Select(p => p.UserId).SingleAsync();
                db.FishingAttempts.Add(new FishingAttempt { Id = Guid.NewGuid(), UserId = userId, FishItemId = "fish_163",
                    Size = 50, StartedUtc = DateTime.UtcNow.AddSeconds(-6) });
                await db.SaveChangesAsync();
            }
            var landed = await Catch(client, new CatchFishRequest(Guid.NewGuid(), await LatestAttempt(factory), 50, false, false));
            Assert.Equal("fish_163", landed.FishCatch!.ItemId);
            // Offline in the test, so the farmer falls back to the generic name.
            Assert.Contains(WorldAnnouncements.Recent(), m => m.Text == "Một nông dân vừa câu được một con Legend!");
        });
    }

    private static async Task<Guid> LatestAttempt(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDb>();
        return (await db.FishingAttempts.OrderByDescending(a => a.StartedUtc).FirstAsync()).Id;
    }

    private static async Task<GameSnapshot> Catch(HttpClient client, CatchFishRequest request)
    {
        using var response = await client.PostAsJsonAsync("/api/game/fish/catch", request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
    }

    private static async Task WithFarmer(
        Func<Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>, HttpClient, Task> body)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-fishparity-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "fish.db"),
                "FishingParityTestsSecret_2026_LongEnough!");
            using var client = factory.CreateClient();
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("parityangler", "parityangler@example.com", "Password123!", "Password123!"));
            register.EnsureSuccessStatusCode();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            await body(factory, client);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
