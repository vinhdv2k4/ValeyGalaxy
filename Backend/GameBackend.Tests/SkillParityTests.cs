using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DailyEvents;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Parity of skills with Farmer.gainExperience / checkForLevelGain / newLevels, LevelUpMenu (the night's
/// screens, AddMissedProfessionChoices, the recipes of a level) and Object.getPriceAfterMultipliers (1.5).
/// </summary>
[Collection("Database")]
public sealed class SkillParityTests
{
    [Fact]
    public void ExperienceAddsEveryCrossedLevelToNewLevels()
    {
        int[] xp = [90, 0, 0, 0, 14_990];
        var pending = new List<PendingLevel>();
        // 90 + 300 crosses 100 and 380: Farmer.newLevels gets (0, 1) and (0, 2), the level counts at once.
        GameProgression.AddExperience(xp, pending, 0, 300);
        Assert.Equal(390, xp[0]);
        Assert.Equal(2, GameProgression.LevelFromExperience(xp[0]));
        Assert.Equal([new PendingLevel(0, 1), new PendingLevel(0, 2)], pending);
        // Luck (5) and nothing at all are ignored.
        GameProgression.AddExperience(xp, pending, 5, 500);
        GameProgression.AddExperience(xp, pending, 0, 0);
        Assert.Equal(2, pending.Count);
        // 15000 is level 10; experience goes on past it without more levels.
        GameProgression.AddExperience(xp, pending, 4, 10);
        GameProgression.AddExperience(xp, pending, 4, 50_000);
        Assert.Equal(65_000, xp[4]);
        Assert.Equal(new PendingLevel(4, 10), Assert.Single(pending, level => level.Skill == 4));
        int[] thresholds = [100, 380, 770, 1300, 2150, 3300, 4800, 6900, 10000, 15000];
        for (int level = 1; level <= 10; level++)
        {
            Assert.Equal(level - 1, GameProgression.LevelFromExperience(thresholds[level - 1] - 1));
            Assert.Equal(level, GameProgression.LevelFromExperience(thresholds[level - 1]));
        }
    }

    [Fact]
    public void MissedProfessionsComeBackAndRecipesWaitForTheirNight()
    {
        // LevelUpMenu.AddMissedProfessionChoices: a passed 5 or 10 without its profession is asked again.
        var progress = new PlayerProgress { Professions = [0] };
        int[] xp = [15_000, 2_150, 0, 0, 100];
        GameProgression.AddMissedProfessionChoices(xp, progress);
        Assert.Equal([new PendingLevel(0, 10), new PendingLevel(1, 5)], progress.NewLevels);
        GameProgression.AddMissedProfessionChoices(xp, progress);
        Assert.Equal(2, progress.NewLevels.Count);

        // A level's recipes are learned on its screen; the Statue's re-asked 5 and 10 hide none.
        var gained = new List<PendingLevel> { new(0, 8), new(0, 9) };
        Assert.Equal(7, GameProgression.RecipeSkillLevel([10_000, 0, 0, 0, 0], gained, 0));
        Assert.Equal(9, GameProgression.RecipeSkillLevel([10_000, 0, 0, 0, 0], [], 0));
        Assert.Equal(10, GameProgression.RecipeSkillLevel([15_000, 0, 0, 0, 0],
            [new PendingLevel(0, 5), new PendingLevel(0, 10)], 0));
        Assert.Equal(5, GameProgression.RecipeSkillLevel([3_300, 0, 0, 0, 0],
            [new PendingLevel(0, 5), new PendingLevel(0, 6)], 0));
    }

    [Fact]
    public async Task TheNightsScreensCloseOnTheServerAndProfessionsPriceLikeTheOriginal()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-skills-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "skills.db"),
            "SkillParityTestsSecret_2026_LongEnoughToSign");
        try
        {
            using var client = factory.CreateClient();
            using var registration = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("leveler", "leveler@example.com", "Password123!", "Password123!"));
            registration.EnsureSuccessStatusCode();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await registration.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            async Task Edit(Action<PlayerState, PlayerProgress> change)
            {
                using var scope = factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var user = await db.Users.SingleAsync(u => u.Username == "leveler");
                var state = await db.PlayerStates.SingleAsync(s => s.UserId == user.Id);
                var progress = PlayerProgress.FromJson(state.ProgressJson);
                change(state, progress);
                state.ProgressJson = JsonSerializer.Serialize(progress);
                await db.SaveChangesAsync();
            }
            async Task<GameSnapshot> Ok(Task<HttpResponseMessage> call)
            {
                using var response = await call;
                Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
                return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
            }
            async Task Refused(Task<HttpResponseMessage> call)
            {
                using var response = await call;
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            }
            Task<HttpResponseMessage> Close(int skill, int level) =>
                client.PostAsJsonAsync("/api/game/levelup", new LevelUpRequest(Guid.NewGuid(), skill, level));

            // Farming 5 without its profession, and a combat 4 still waiting for its screen.
            await Edit((state, progress) =>
            {
                state.SkillsJson = "[2150,0,0,0,1300]";
                progress.NewLevels = [new(4, 4)];
            });
            var night = (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
            Assert.Equal([new PendingLevel(4, 4), new PendingLevel(0, 5)], night.NewLevels);
            // A profession level closes only by choosing; another level by its OK button.
            await Refused(Close(0, 5));
            var closed = await Ok(Close(4, 4));
            Assert.Equal([new PendingLevel(0, 5)], closed.NewLevels);
            await Ok(Close(4, 4));
            var chosen = await Ok(client.PostAsJsonAsync("/api/game/profession",
                new ProfessionRequest(Guid.NewGuid(), 0, 5, 1)));
            Assert.Empty(chosen.NewLevels);
            Assert.Equal([1], chosen.Professions);

            // Object.getPriceAfterMultipliers by category: Rancher, Tiller, Artisan, Fisher + Angler, Tapper,
            // Blacksmith, Gemologist.
            (string Id, int Expected)[] sales =
            [
                ("object_395", 150),                // Coffee: no category, no Artisan bonus
                ("object_445", (int)(500 * 1.4f)),  // Caviar (-26)
                ("object_197", (int)(300 * 1.2f)),  // Cheese Cauli.: Rancher's "cheese" name match
                ("object_107", 350),                // Dinosaur Egg is an artifact, not an egg
                ("object_440", (int)(340 * 1.2f)),  // Wool
                ("object_815", (int)(50 * 1.1f)),   // Tea Leaves (-75)
                ("object_20", 60),                  // Leek (-81 forage)
                ("object_410", (int)(20 * 1.1f)),   // Blackberry from a bush (-79, not spawned)
                ("object_396", 80),                 // Spice Berry, spawned forage
                ("fish_682", (int)(1000 * 1.5f)),   // Mutant Carp (-4) with the Angler
                ("object_152", 20),                 // Seaweed is no fish
                ("object_724", (int)(200 * 1.25f)), // Maple Syrup (-27)
                ("object_336", (int)(250 * 1.5f)),  // Gold Bar
                ("object_910", (int)(3000 * 1.5f)), // Radioactive Bar
                ("object_72", (int)(750 * 1.3f))    // Diamond (-2)
            ];
            await Edit((state, progress) =>
            {
                progress.Professions = [0, 1, 4, 6, 8, 15, 20, 23];
                state.BagSize = 36;
                state.InventoryJson = JsonSerializer.Serialize(sales.Select((sale, slot) =>
                    new StackEntry { Slot = slot, ItemId = sale.Id, Amount = 1 }));
            });
            // The shipping bin is used from beside it.
            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(71.5f, -15.5f, 0f, 1f, "Farm"))).EnsureSuccessStatusCode();
            for (int slot = 0; slot < sales.Length; slot++)
            {
                var shipped = await Ok(client.PostAsJsonAsync("/api/game/shipping/deposit",
                    new SellRequest(Guid.NewGuid(), slot, sales[slot].Id, 1)));
                var entry = shipped.Shipping.Single(e => e.ItemId == sales[slot].Id);
                Assert.True(sales[slot].Expected == entry.UnitPrice, $"{sales[slot].Id}: {entry.UnitPrice} != {sales[slot].Expected}");
            }
        }
        finally
        {
            factory.Dispose();
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch { }
        }
    }

    [Fact]
    public async Task TheGatherersSecondForageGivesItsOwnExperience()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-gatherer-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "gatherer.db"),
            "SkillParityGathererSecret_2026_LongEnough");
        try
        {
            using var client = factory.CreateClient();
            using var registration = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("gatherer", "gatherer@example.com", "Password123!", "Password123!"));
            registration.EnsureSuccessStatusCode();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await registration.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            var tiles = ForageSpawns.ParseTiles(File.ReadAllText(
                Path.Combine(AppContext.BaseDirectory, "ContentData", "ForageTiles.txt")));
            int doubles = 0;
            foreach (int day in new[] { 6, 7, 8, 9, 10, 11, 12, 13 })
            {
                using (var scope = factory.Services.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                    var user = await db.Users.SingleAsync(u => u.Username == "gatherer");
                    var state = await db.PlayerStates.SingleAsync(s => s.UserId == user.Id);
                    var progress = PlayerProgress.FromJson(state.ProgressJson);
                    progress.Professions = [13];
                    state.ProgressJson = JsonSerializer.Serialize(progress);
                    state.GameDay = day;
                    state.InventoryJson = "[]";
                    state.BagSize = 36;
                    await db.SaveChangesAsync();
                }
                foreach (var spot in ForageSpawns.ForDay(tiles, "Town", day))
                {
                    var before = (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
                    (await client.PostAsJsonAsync("/api/world/presence/sync",
                        new WorldPlayerSyncRequest(spot.X + 0.5f, 0.5f - spot.Y, 0, 1, "Town"))).EnsureSuccessStatusCode();
                    using var picked = await client.PostAsJsonAsync("/api/game/forage/pick",
                        new ForagePickRequest(Guid.NewGuid(), "Town", spot.X, spot.Y));
                    if (!picked.IsSuccessStatusCode) continue;
                    var after = (await picked.Content.ReadFromJsonAsync<GameSnapshot>())!;
                    int gained = after.Inventory.Sum(s => s.Amount) - before.Inventory.Sum(s => s.Amount);
                    Assert.Equal(7 * gained, after.SkillExperience[2] - before.SkillExperience[2]);
                    if (gained == 2) doubles++;
                }
            }
            Assert.True(doubles > 0, "no Gatherer double in the sample");
        }
        finally
        {
            factory.Dispose();
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch { }
        }
    }
}
