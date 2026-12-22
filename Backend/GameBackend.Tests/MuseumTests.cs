using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>The museum takes one of each artifact and mineral; Gunther rewards the growing collection.</summary>
[Collection("Database")]
public sealed class MuseumTests
{
    [Fact]
    public void TheRewardTableCoversEveryMuseumRewardKey()
    {
        // LibraryMuseum.getRewardsForPlayer has 30 rewards; the 60th piece only brings Gunther to the farm with the key.
        Assert.Equal(30, GameStateEndpoints.MuseumRewardTable.Select(reward => reward.Key).Distinct().Count());
        Assert.Equal(30, GameStateEndpoints.MuseumRewardTable.Length);
        // The museum map has a table for every one of the 95 pieces.
        Assert.Equal(102, GameStateEndpoints.MuseumTables.Length);
    }

    [Fact]
    public async Task DonationsAreCheckedCountedAndRewarded()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-museum-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "museum.db"),
                "MuseumTestsSecret_2026_LongEnough!");
            using var client = factory.CreateClient();
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("curator", "curator@example.com", "Password123!", "Password123!"));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                string bag = JsonSerializer.Serialize(new StackEntry[]
                {
                    new() { Slot = 0, ItemId = "object_96", Amount = 2 },   // Dwarf Scroll I
                    new() { Slot = 1, ItemId = "object_97", Amount = 1 },
                    new() { Slot = 2, ItemId = "object_98", Amount = 1 },
                    new() { Slot = 3, ItemId = "object_99", Amount = 1 },
                    new() { Slot = 4, ItemId = "object_60", Amount = 1 },   // Emerald (a mineral)
                    new() { Slot = 5, ItemId = "object_114", Amount = 2 },  // Ancient Seed (an artifact)
                    new() { Slot = 6, ItemId = "parsnip", Amount = 5 },
                    new() { Slot = 7, ItemId = "object_102", Amount = 2 }   // two Lost Books
                });
                await db.PlayerStates.ExecuteUpdateAsync(setters => setters.SetProperty(s => s.InventoryJson, bag));
            }
            Task Stand(string location, float x = 3.5f) => client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(x, -9.5f, 0, 1, location)).ContinueWith(task => task.Result.EnsureSuccessStatusCode());
            Task<HttpResponseMessage> Donate(int slot, string id) =>
                client.PostAsJsonAsync("/api/game/museum/donate", new MuseumDonateRequest(Guid.NewGuid(), slot, id));

            // Only inside the museum, at Gunther's counter.
            await Stand("Town");
            Assert.Equal(HttpStatusCode.BadRequest, (await Donate(0, "object_96")).StatusCode);
            await Stand(GameStateEndpoints.MuseumLocation, 30f);
            Assert.Equal(HttpStatusCode.BadRequest, (await Donate(0, "object_96")).StatusCode);
            await Stand(GameStateEndpoints.MuseumLocation);
            // Only artifacts and minerals.
            Assert.Equal(HttpStatusCode.BadRequest, (await Donate(6, "parsnip")).StatusCode);
            (await Donate(0, "object_96")).EnsureSuccessStatusCode();
            // One of each kind.
            Assert.Equal(HttpStatusCode.BadRequest, (await Donate(0, "object_96")).StatusCode);
            (await Donate(1, "object_97")).EnsureSuccessStatusCode();
            (await Donate(2, "object_98")).EnsureSuccessStatusCode();
            (await Donate(3, "object_99")).EnsureSuccessStatusCode();
            (await Donate(4, "object_60")).EnsureSuccessStatusCode();
            var afterFive = await Donate(5, "object_114");
            afterFive.EnsureSuccessStatusCode();
            var state = (await afterFive.Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.Equal(new[] { 96, 97, 98, 99, 60, 114 }, state.MuseumDonations);
            Assert.Equal(new[] { "dwarf", "ancient_seed", "ancient_seed_recipe", "museum5" }, state.MuseumRewardsPending);

            // Pieces stand on their own tables (artifacts first, in order), and every piece held or
            // given counts as found on the collections page.
            Assert.Contains(new MuseumPlacement(96, 26, 5), state.MuseumPlacements);
            Assert.Contains(new MuseumPlacement(97, 29, 5), state.MuseumPlacements);
            Assert.Equal(new[] { 96, 97, 98, 99, 114 }, state.ArtifactsFound);
            Assert.Equal(new[] { 60 }, state.MineralsFound);
            // Lost books never stay in the bag: they go to the library.
            Assert.Equal(2, state.LostBooksFound);
            Assert.DoesNotContain(state.Inventory, s => s.ItemId == "object_102");

            // Rearranging: a piece only goes on a free table (isTileSuitableForMuseumPiece).
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/game/museum/arrange",
                new MuseumArrangeRequest(Guid.NewGuid(), 96, 29, 5))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/game/museum/arrange",
                new MuseumArrangeRequest(Guid.NewGuid(), 96, 3, 9))).StatusCode);
            var moved = (await (await client.PostAsJsonAsync("/api/game/museum/arrange",
                new MuseumArrangeRequest(Guid.NewGuid(), 60, 48, 7))).Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.Contains(new MuseumPlacement(60, 48, 7), moved.MuseumPlacements);

            // Gunther's menu: the rewards in order, taken one at a time.
            Assert.Equal(new[]
            {
                new MuseumRewardStatus("dwarf", "object_326", 1, null, "canUnderstandDwarves"),
                new MuseumRewardStatus("ancient_seed", "object_499", 1, null, null),
                new MuseumRewardStatus("ancient_seed_recipe", null, 1, "Ancient Seeds", null),
                new MuseumRewardStatus("museum5", "seeds_cauliflower", 9, null, null)
            }, moved.MuseumRewards);
            Task<HttpResponseMessage> Claim(string? key) =>
                client.PostAsJsonAsync("/api/game/museum/rewards", new MuseumClaimRequest(Guid.NewGuid(), key));
            // Not earned yet, or no such reward.
            Assert.Equal(HttpStatusCode.BadRequest, (await Claim("museum10")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Claim(null)).StatusCode);
            GameSnapshot rewarded = null!;
            foreach (string key in new[] { "museum5", "dwarf", "ancient_seed_recipe", "ancient_seed" })
            {
                var claimed = await Claim(key);
                Assert.True(claimed.IsSuccessStatusCode, await claimed.Content.ReadAsStringAsync());
                rewarded = (await claimed.Content.ReadFromJsonAsync<GameSnapshot>())!;
                Assert.DoesNotContain(key, rewarded.MuseumRewardsPending);
                // Never twice.
                Assert.Equal(HttpStatusCode.BadRequest, (await Claim(key)).StatusCode);
            }
            Assert.Empty(rewarded.MuseumRewardsPending);
            Assert.Contains(rewarded.Inventory, s => s.ItemId == "seeds_cauliflower" && s.Amount == 9);
            Assert.Contains(rewarded.Inventory, s => s.ItemId == "object_499" && s.Amount == 1);
            Assert.Contains("Ancient Seeds", rewarded.LearnedShopRecipes);
            Assert.Contains("canUnderstandDwarves", rewarded.Milestones.Seen);

            // The learned recipe crafts: the spare Ancient Seed artifact becomes Ancient Seeds.
            var crafted = await client.PostAsJsonAsync("/api/game/craft", new CraftItemRequest(Guid.NewGuid(), "Ancient Seeds"));
            Assert.True(crafted.IsSuccessStatusCode, await crafted.Content.ReadAsStringAsync());
            Assert.Contains((await crafted.Content.ReadFromJsonAsync<GameSnapshot>())!.Inventory,
                s => s.ItemId == "object_499" && s.Amount == 2);
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { }
        }
    }
}
