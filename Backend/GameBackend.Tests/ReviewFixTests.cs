using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Regressions found by the whole-project review (2026-12-05).</summary>
[Collection("Database")]
public sealed class ReviewFixTests
{
    private const string TestSecret = "ReviewFixTestsSecret_2026_MustBeLongEnough!!";

    private static async Task<(HttpClient Client, Guid UserId)> SignIn(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory,
        string prefix)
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

    [Fact]
    public async Task HarvestingAWateredRegrowingCropKeepsItWateredForTonight()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-review-regrow-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "regrow.db"), TestSecret);
            var (client, userId) = await SignIn(factory, "regrow_");
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                db.FarmCropStates.Add(new FarmCropState
                {
                    UserId = userId, TileX = 6, TileY = 5, SeedItemId = "seeds_green_bean",
                    HarvestItemId = "green_bean", DaysToGrow = 10, GrowthDays = 10, RegrowDays = 3,
                    ReadyGameDay = 1, ReadyUtc = DateTime.UtcNow.AddDays(-1), IsWatered = true
                });
                await db.SaveChangesAsync();
            }
            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(6.5f, -5.5f, 0, -1, "Farm"))).EnsureSuccessStatusCode();
            (await client.PostAsJsonAsync("/api/game/farm/harvest",
                new HarvestFarmCropRequest(Guid.NewGuid(), 6, 5))).EnsureSuccessStatusCode();
            (await client.PostAsJsonAsync("/api/game/day/advance",
                new AdvanceDayRequest(Guid.NewGuid(), 2))).EnsureSuccessStatusCode();

            var farm = (await client.GetFromJsonAsync<FarmCropListResponse>("/api/game/farm/crops"))!;
            var crop = Assert.Single(farm.Crops);
            Assert.True(crop.HasHarvested);
            Assert.Equal(2, crop.RegrowDaysLeft);
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { }
        }
    }

    [Fact]
    public async Task ShippingPastTheMoneyCapStillEndsTheDay()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-review-cap-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "cap.db"), TestSecret);
            var (client, userId) = await SignIn(factory, "cap_");
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                await db.PlayerStates.Where(s => s.UserId == userId).ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.Money, 999_999_000L)
                    .SetProperty(s => s.ShippingJson, JsonSerializer.Serialize(new[] { new ShippingEntry("parsnip", 100, 35) })));
            }
            (await client.PostAsJsonAsync("/api/game/day/advance",
                new AdvanceDayRequest(Guid.NewGuid(), 2))).EnsureSuccessStatusCode();
            var state = await client.GetFromJsonAsync<JsonElement>("/api/game/state");
            Assert.Equal(2, state.GetProperty("gameDay").GetInt32());
            Assert.Equal(999_999_999L, state.GetProperty("money").GetInt64());
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { }
        }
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

    private static async Task<NpcFriendship> Friend(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory,
        Guid userId, string npc)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDb>();
        return await db.NpcFriendships.AsNoTracking().SingleAsync(f => f.UserId == userId && f.NpcName == npc);
    }

    [Fact]
    public async Task TwoGiftsInAWeekGiveTenPointsOnceWhenTheSundayWeekStarts()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-review-giftweek-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "giftweek.db"), TestSecret);
            var (client, userId) = await SignIn(factory, "giftweek_");
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                // Two gifts each on Tuesday 2 and Wednesday 3 (gift week 0 = days 1-6).
                db.NpcFriendships.Add(new NpcFriendship { UserId = userId, NpcName = "Abigail", Points = 100,
                    LastGiftDay = 3, GiftWeek = 0, GiftsThisWeek = 2 });
                db.NpcFriendships.Add(new NpcFriendship { UserId = userId, NpcName = "Sebastian", Points = 100,
                    LastGiftDay = 3, GiftWeek = 0, GiftsThisWeek = 1 });
                await db.SaveChangesAsync();
            }
            await Edit(factory, userId, state => state.GameDay = 5);
            (await client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), 6))).EnsureSuccessStatusCode();
            Assert.Equal(98, (await Friend(factory, userId, "Abigail")).Points); // Saturday: same week (-2, not talked to)
            (await client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), 7))).EnsureSuccessStatusCode();
            var abigail = await Friend(factory, userId, "Abigail");
            Assert.Equal(106, abigail.Points); // Sunday: a new week, +10 for the two gifts
            Assert.Equal(0, abigail.GiftsThisWeek);
            Assert.Equal(96, (await Friend(factory, userId, "Sebastian")).Points); // one gift: no bonus
            (await client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), 8))).EnsureSuccessStatusCode();
            Assert.Equal(104, (await Friend(factory, userId, "Abigail")).Points); // paid once only

            // A week that began without a night in between (admin day jump): paid with the next gift, once.
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var row = await db.NpcFriendships.SingleAsync(f => f.UserId == userId && f.NpcName == "Abigail");
                row.GiftsThisWeek = 2;
                row.GiftWeek = 1;
                row.LastGiftDay = 8;
                await db.SaveChangesAsync();
            }
            await Edit(factory, userId, state => state.GameDay = 15);
            var bag = await client.GetFromJsonAsync<JsonElement>("/api/game/state");
            var wood = bag.GetProperty("inventory").EnumerateArray().First(s => s.GetProperty("itemId").GetString() == "wood");
            var gift = await client.PostAsJsonAsync("/api/game/npc/gift", new NpcGiftRequest(Guid.NewGuid(), "Abigail",
                wood.GetProperty("slot").GetInt32(), "wood"));
            gift.EnsureSuccessStatusCode();
            int reaction = (await gift.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("giftReaction").GetProperty("points").GetInt32();
            abigail = await Friend(factory, userId, "Abigail");
            Assert.Equal(Math.Clamp(104 + 10 + reaction, 0, 2249), abigail.Points);
            Assert.Equal(1, abigail.GiftsThisWeek);
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { }
        }
    }

    [Fact]
    public async Task SpeedGroOnAPlantedSeedCountsAgriculturistOnceOnTheCropsOwnDays()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-review-speedgro-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "speedgro.db"), TestSecret);
            var (client, userId) = await SignIn(factory, "speedgro_");
            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(6.5f, -5.5f, 0, -1, "Farm"))).EnsureSuccessStatusCode();
            (await client.PostAsJsonAsync("/api/game/farm/soil", new FarmSoilRequest(Guid.NewGuid(), 6, 5, false))).EnsureSuccessStatusCode();
            await Edit(factory, userId, state =>
            {
                var progress = System.Text.Json.Nodes.JsonNode.Parse(state.ProgressJson)!.AsObject();
                progress["Professions"] = new System.Text.Json.Nodes.JsonArray(5);
                state.ProgressJson = progress.ToJsonString();
                var inventory = JsonSerializer.Deserialize<List<StackEntry>>(state.InventoryJson)!;
                int free = Enumerable.Range(0, state.BagSize).First(slot => inventory.All(s => s.Slot != slot));
                inventory.Add(new StackEntry { Slot = free, ItemId = "object_918", Amount = 1 });
                state.InventoryJson = JsonSerializer.Serialize(inventory);
            });
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                // Green Bean (phases 1 1 1 3 4) sown by an Agriculturist: 10 days less ceil(1.0) = 9.
                db.FarmCropStates.Add(new FarmCropState
                {
                    UserId = userId, TileX = 6, TileY = 5, SeedItemId = "seeds_green_bean",
                    HarvestItemId = "green_bean", DaysToGrow = 9, GrowthDays = 0, RegrowDays = 3,
                    ReadyGameDay = 10, ReadyUtc = DateTime.UtcNow.AddDays(1)
                });
                await db.SaveChangesAsync();
            }
            (await client.PostAsJsonAsync("/api/game/farm/fertilize",
                new FertilizeRequest(Guid.NewGuid(), 6, 5, "object_918"))).EnsureSuccessStatusCode();

            // applySpeedIncreases on the 10 days: 0.33f + 0.1f, ceil(4.3) = 5 days off the phases
            // 1 1 1 3 4 -> 1 -1 0 2 3. Crop.newDay skips the -1 and 0 phases without a night, so the
            // bean needs 1 + 2 + 3 = 6 nights (not the 5 of the plain sum).
            var crop = Assert.Single((await client.GetFromJsonAsync<FarmCropListResponse>("/api/game/farm/crops"))!.Crops);
            Assert.Equal(6, crop.DaysToGrow);
            Assert.Equal(7, crop.ReadyGameDay);
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { }
        }
    }

    [Fact]
    public async Task ChestsOnlyTakeAndGiveItemsToAFarmerStandingNextToThem()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-review-chest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "chest.db"), TestSecret);
            var (client, userId) = await SignIn(factory, "chest_");
            var chestId = Guid.NewGuid();
            await Edit(factory, userId, state => state.ChestsJson = JsonSerializer.Serialize(new[]
            {
                new ChestEntry { Id = chestId, Name = "Rương", Location = "FarmHouse", TileX = 5, TileY = 5,
                    Slots = [new StackEntry { Slot = 0, ItemId = "wood", Amount = 3 }] }
            }));

            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(25.5f, -9.5f, 0, -1, "FarmHouse"))).EnsureSuccessStatusCode();
            var far = await client.PostAsJsonAsync("/api/game/chests/quick-move",
                new ChestQuickMoveRequest(Guid.NewGuid(), chestId.ToString(), true, 0, 0));
            Assert.Equal(System.Net.HttpStatusCode.BadRequest, far.StatusCode);
            Assert.Contains("lại gần rương", (await far.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
            var farTransfer = await client.PostAsJsonAsync("/api/game/transfer",
                new TransferRequest(Guid.NewGuid(), chestId.ToString(), 0, null, 11, 1));
            Assert.Equal(System.Net.HttpStatusCode.BadRequest, farTransfer.StatusCode);

            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(5.5f, -6.5f, 0, -1, "FarmHouse"))).EnsureSuccessStatusCode();
            (await client.PostAsJsonAsync("/api/game/chests/quick-move",
                new ChestQuickMoveRequest(Guid.NewGuid(), chestId.ToString(), true, 0, 0))).EnsureSuccessStatusCode();
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { }
        }
    }
}
