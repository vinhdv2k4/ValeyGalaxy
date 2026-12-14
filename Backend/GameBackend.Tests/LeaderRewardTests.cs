using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Each real day's top ten win diamonds, the top three also machines; first place also brings the crop fairy.</summary>
[Collection("Database")]
public sealed class LeaderRewardTests
{
    [Fact]
    public void VietnamDayEndsAtLocalMidnight()
    {
        var lateEvening = new DateTime(2026, 11, 20, 16, 59, 0, DateTimeKind.Utc); // 23:59 in Vietnam
        Assert.Equal(new DateOnly(2026, 11, 20), LeaderRewards.VietnamDate(lateEvening));
        Assert.Equal(new DateOnly(2026, 11, 21), LeaderRewards.VietnamDate(lateEvening.AddMinutes(1)));
        Assert.Equal(new DateTime(2026, 11, 20, 17, 0, 0, DateTimeKind.Utc), LeaderRewards.NextVietnamMidnightUtc(lateEvening));
    }

    [Fact]
    public void TopTenWinDiamondsAndOnlyThePodiumWinsMachines()
    {
        var day = new DateOnly(2026, 11, 20);
        int[] expected = { 10, 7, 5, 3, 3, 3, 1, 1, 1, 1 };
        for (int rank = 1; rank <= 10; rank++)
        {
            var prizes = LeaderRewards.PrizesFor(rank, day);
            Assert.Contains(prizes, p => p.ItemId == "object_72" && p.Amount == expected[rank - 1]);
            Assert.Equal(rank <= 3, prizes.Count > 1);
        }
        Assert.Equal(0, LeaderRewards.DiamondsFor(11));
    }

    [Fact]
    public async Task TopFarmersAreRewardedOnceAndTheFairyRipensCrops()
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
            using var carol = await Farmer("Carol");
            var day = new DateOnly(2026, 11, 20);
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                Guid Id(string name) => db.Users.Single(u => u.Username == name).Id;
                Guid aliceId = Id("alice"), bobId = Id("bob"), carolId = Id("carol");
                string key = DailyEarnings.Key(day), nextKey = DailyEarnings.Key(day.AddDays(1));
                await db.PlayerStates.ExecuteUpdateAsync(s => s.SetProperty(p => p.InventoryJson, "[]"));
                await db.PlayerStates.Where(p => p.UserId == aliceId).ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.TodayKey, key).SetProperty(p => p.TodayEarnings, 1000L));
                // Bob sold something just after midnight: the day being settled moved to the previous-day slot.
                await db.PlayerStates.Where(p => p.UserId == bobId).ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.PrevKey, key).SetProperty(p => p.PrevEarnings, 500L)
                    .SetProperty(p => p.TodayKey, nextKey).SetProperty(p => p.TodayEarnings, 5000L));
                // A rich farmer who earned nothing that day wins nothing.
                await db.PlayerStates.Where(p => p.UserId == carolId).ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.TotalEarnings, 1_000_000L));
                db.FarmCropStates.Add(new FarmCropState { UserId = aliceId, TileX = 5, TileY = 5, SeedItemId = "seeds_parsnip",
                    HarvestItemId = "parsnip", DaysToGrow = 4, ReadyGameDay = 5, ReadyUtc = DateTime.UtcNow });
                await db.SaveChangesAsync();

                Assert.Equal(2, await LeaderRewards.Settle(db, day));
                Assert.Equal(0, await LeaderRewards.Settle(db, day)); // a day is settled once
            }

            async Task<LeaderRewardView[]> Pending(HttpClient client) =>
                (await client.GetFromJsonAsync<LeaderRewardList>("/api/game/leader-rewards"))!.Rewards;
            var first = Assert.Single(await Pending(alice));
            Assert.Equal(1, first.Rank);
            Assert.True(first.Fairy);
            var second = Assert.Single(await Pending(bob));
            Assert.Equal(2, second.Rank);
            Assert.False(second.Fairy);
            Assert.Empty(await Pending(carol)); // nothing earned, no prize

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
