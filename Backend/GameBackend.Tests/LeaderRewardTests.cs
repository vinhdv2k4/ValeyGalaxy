using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Prizes wait on the server until they are claimed; those of the old daily leaderboard could bring the crop fairy.</summary>
[Collection("Database")]
public sealed class LeaderRewardTests
{
    [Fact]
    public void VietnamDayEndsAtLocalMidnight()
    {
        var lateEvening = new DateTime(2026, 11, 20, 16, 59, 0, DateTimeKind.Utc); // 23:59 in Vietnam
        Assert.Equal(new DateOnly(2026, 11, 20), LeaderRewards.VietnamDate(lateEvening));
        Assert.Equal(new DateOnly(2026, 11, 21), LeaderRewards.VietnamDate(lateEvening.AddMinutes(1)));
    }

    [Fact]
    public async Task WaitingPrizesAreClaimedOnceAndTheFairyRipensCrops()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-leader-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "leader.db"),
                "LeaderRewardTestsSecret_2026_LongEnough!");
            async Task<HttpClient> Farmer(string name)
            {
                var client = factory.CreateClient();
                var register = await client.PostAsJsonAsync("/api/auth/register",
                    new RegisterRequest(name.ToLowerInvariant(), name.ToLowerInvariant() + "@example.com", "Password123!", "Password123!"));
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                    (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
                (await client.PutAsJsonAsync("/api/farmer",
                    new FarmerDto(name, name + " Farm", "Rain", 0, 0, 0, 0, 0, 1, 0, 0, 0))).EnsureSuccessStatusCode();
                (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
                return client;
            }
            using var alice = await Farmer("Alice");
            using var bob = await Farmer("Bob");
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                Guid Id(string name) => db.Users.Single(u => u.Username == name).Id;
                Guid aliceId = Id("alice"), bobId = Id("bob");
                await db.PlayerStates.ExecuteUpdateAsync(s => s.SetProperty(p => p.InventoryJson, "[]"));
                db.LeaderRewardGrants.AddRange(
                    new LeaderRewardGrant { Id = Guid.NewGuid(), Day = "2026-11-20", UserId = aliceId, Rank = 1, Fairy = true, ItemsJson =
                        JsonSerializer.Serialize(new LeaderRewardItem[] { new("object_72", 10), new("big_craftable_12", 1), new("object_645", 2) }) },
                    new LeaderRewardGrant { Id = Guid.NewGuid(), Day = "2026-11-20", UserId = bobId, Rank = 2, ItemsJson =
                        JsonSerializer.Serialize(new LeaderRewardItem[] { new("object_72", 7) }) });
                db.FarmCropStates.Add(new FarmCropState { UserId = aliceId, TileX = 5, TileY = 5, SeedItemId = "seeds_parsnip",
                    HarvestItemId = "parsnip", DaysToGrow = 4, ReadyGameDay = 5, ReadyUtc = DateTime.UtcNow });
                await db.SaveChangesAsync();
            }

            async Task<LeaderRewardView[]> Pending(HttpClient client) =>
                (await client.GetFromJsonAsync<LeaderRewardList>("/api/game/leader-rewards"))!.Rewards;
            var first = Assert.Single(await Pending(alice));
            Assert.Equal(1, first.Rank);
            Assert.True(first.Fairy);
            var second = Assert.Single(await Pending(bob));
            Assert.Equal(2, second.Rank);
            Assert.False(second.Fairy);

            var claimed = await alice.PostAsJsonAsync("/api/game/leader-rewards/claim",
                new ClaimLeaderRewardsRequest(Guid.NewGuid()));
            claimed.EnsureSuccessStatusCode();
            var bag = (await claimed.Content.ReadFromJsonAsync<GameSnapshot>())!.Inventory;
            Assert.Contains(bag, s => s.ItemId == "big_craftable_12");
            Assert.Contains(bag, s => s.ItemId == "object_645" && s.Amount == 2);
            Assert.Contains(bag, s => s.ItemId == "object_72" && s.Amount == 10);
            Assert.Empty(await Pending(alice));
            Assert.Equal(HttpStatusCode.BadRequest, (await alice.PostAsJsonAsync("/api/game/leader-rewards/claim",
                new ClaimLeaderRewardsRequest(Guid.NewGuid()))).StatusCode);

            // That night the fairy ripens the growing parsnip.
            var morning = await alice.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), 2));
            morning.EnsureSuccessStatusCode();
            Assert.Equal(new FairyVisitRecord(2, 1, 5, 5), (await morning.Content.ReadFromJsonAsync<GameSnapshot>())!.FairyVisit);
            var crop = Assert.Single((await alice.GetFromJsonAsync<FarmCropListResponse>("/api/game/farm/crops"))!.Crops);
            Assert.Equal(crop.DaysToGrow, crop.GrowthDays);
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { }
        }
    }
}
