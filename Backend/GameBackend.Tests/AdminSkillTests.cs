using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

/// <summary>The admin skill cheat: sets levels, drops professions above them, and is admin-only.</summary>
[Collection("Database")]
public sealed class AdminSkillTests
{
    [Fact]
    public async Task AdminSetsSkillLevelsAndOthersCannot()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-admin-skill-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var settings = new Dictionary<string, string?>
            {
                ["Admin:Usernames"] = "gm", ["Admin:Password"] = "GameMaster123!"
            };
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "admin.db"),
                "AdminSkillTestsSecret_2026_LongEnough!",
                builder => builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings)));
            using var admin = factory.CreateClient();
            using (var login = await admin.PostAsJsonAsync("/api/auth/login", new LoginRequest("gm", "GameMaster123!")))
            {
                Assert.True(login.IsSuccessStatusCode, await login.Content.ReadAsStringAsync());
                admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                    (await login.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            }
            (await admin.GetAsync("/api/game/state")).EnsureSuccessStatusCode();

            using var fishing = await admin.PostAsJsonAsync("/api/admin/skill", new AdminSkillRequest(Guid.NewGuid(), 1, 8));
            Assert.True(fishing.IsSuccessStatusCode, await fishing.Content.ReadAsStringAsync());
            Assert.Equal(8, (await fishing.Content.ReadFromJsonAsync<GameSnapshot>())!.SkillLevels[1]);

            using var all = await admin.PostAsJsonAsync("/api/admin/skill", new AdminSkillRequest(Guid.NewGuid(), -1, 10));
            Assert.All((await all.Content.ReadFromJsonAsync<GameSnapshot>())!.SkillLevels, level => Assert.Equal(10, level));
            Assert.Equal(HttpStatusCode.BadRequest,
                (await admin.PostAsJsonAsync("/api/admin/skill", new AdminSkillRequest(Guid.NewGuid(), 1, 11))).StatusCode);

            // A normal farmer gets nothing from the same request.
            using var farmer = factory.CreateClient();
            using var register = await farmer.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("plainfarmer", "plain@example.com", "Password123!", "Password123!"));
            farmer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            var refused = await farmer.PostAsJsonAsync("/api/admin/skill", new AdminSkillRequest(Guid.NewGuid(), 1, 10));
            Assert.False(refused.IsSuccessStatusCode);

            // The mine cheat opens the elevator down to a floor, for the admin only.
            using var mine = await admin.PostAsJsonAsync("/api/admin/mine", new AdminMineRequest(Guid.NewGuid(), 100));
            Assert.True(mine.IsSuccessStatusCode, await mine.Content.ReadAsStringAsync());
            Assert.Equal(100, (await mine.Content.ReadFromJsonAsync<GameSnapshot>())!.DeepestMineFloor);
            Assert.Equal(HttpStatusCode.BadRequest,
                (await admin.PostAsJsonAsync("/api/admin/mine", new AdminMineRequest(Guid.NewGuid(), 121))).StatusCode);
            Assert.False((await farmer.PostAsJsonAsync("/api/admin/mine",
                new AdminMineRequest(Guid.NewGuid(), 100))).IsSuccessStatusCode);

            // Restoring a room mails its reward for tomorrow: the Pantry's greenhouse repair is that
            // night's event, and the Bulletin Board's two hearts with every villager met who cannot be
            // dated (ccBulletinThankYou) arrive in the morning.
            foreach (string npc in new[] { "Robin", "Abigail" })
                (await admin.PostAsJsonAsync("/api/game/npc/talk", new NpcTalkRequest(Guid.NewGuid(), npc))).EnsureSuccessStatusCode();
            (await admin.PostAsJsonAsync("/api/admin/bundle", new AdminBundleRequest(Guid.NewGuid(), 0, true))).EnsureSuccessStatusCode();
            using var restored = await admin.PostAsJsonAsync("/api/admin/bundle", new AdminBundleRequest(Guid.NewGuid(), 5, true));
            var today = (await restored.Content.ReadFromJsonAsync<GameSnapshot>())!;
            var pantry = Assert.Single(today.Milestones.Rooms, room => room.Id == "pantry");
            Assert.True(pantry.Done);
            Assert.False(pantry.RewardArrived);
            var beforeNight = await admin.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/game/npc/friendships");
            Assert.DoesNotContain(beforeNight.GetProperty("friends").EnumerateArray(),
                friend => friend.GetProperty("points").GetInt32() >= 500);

            using var night = await admin.PostAsJsonAsync("/api/game/day/advance",
                new AdvanceDayRequest(Guid.NewGuid(), today.GameDay + 1));
            Assert.True(night.IsSuccessStatusCode, await night.Content.ReadAsStringAsync());
            var morning = (await night.Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.Equal(today.GameDay + 1, morning.NightEvent!.Day);
            Assert.Equal("greenhouse", morning.NightEvent.Scene);
            Assert.Equal(new[] { "greenhouse" }, morning.NightEvent.Scenes);
            Assert.True(Assert.Single(morning.Milestones.Rooms, room => room.Id == "pantry").RewardArrived);
            var friends = await admin.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/game/npc/friendships");
            var list = friends.GetProperty("friends").EnumerateArray().ToList();
            Assert.Equal(520, Assert.Single(list, friend => friend.GetProperty("npcName").GetString() == "Robin")
                .GetProperty("points").GetInt32());
            Assert.Equal(20, Assert.Single(list, friend => friend.GetProperty("npcName").GetString() == "Abigail")
                .GetProperty("points").GetInt32());
            Assert.All(list, friend => Assert.Contains(friend.GetProperty("npcName").GetString(), new[] { "Robin", "Abigail", "Lewis" }));

            // Undoing the whole center and restoring every room again shows a repair again that night:
            // Utility.pickFarmEvent has one event a night, the Pantry's first.
            (await admin.PostAsJsonAsync("/api/admin/bundle", new AdminBundleRequest(Guid.NewGuid(), -1, false))).EnsureSuccessStatusCode();
            using var restoreAll = await admin.PostAsJsonAsync("/api/admin/bundle", new AdminBundleRequest(Guid.NewGuid(), -1, true));
            var allDay = (await restoreAll.Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.All(allDay.Milestones.Rooms, room => Assert.False(room.RewardArrived));
            using var second = await admin.PostAsJsonAsync("/api/game/day/advance",
                new AdvanceDayRequest(Guid.NewGuid(), allDay.GameDay + 1));
            Assert.True(second.IsSuccessStatusCode, await second.Content.ReadAsStringAsync());
            var secondMorning = (await second.Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.Equal(new[] { "greenhouse" }, secondMorning.NightEvent!.Scenes);
            Assert.All(secondMorning.Milestones.Rooms, room => Assert.True(room.RewardArrived));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
