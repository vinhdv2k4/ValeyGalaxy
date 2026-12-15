using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

/// <summary>Farm.spawnWeedsAndStones on day 1 of a month: server-side, persisted and clearable.</summary>
[Collection("Database")]
public sealed class FarmDebrisTests
{
    [Fact]
    public async Task NewMonthSpreadsDebrisExceptInWinter()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-debris-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var settings = new Dictionary<string, string?> { ["Admin:Usernames"] = "gm", ["Admin:Password"] = "GameMaster123!" };
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "debris.db"),
                "FarmDebrisTestsSecret_2026_LongEnough!",
                builder => builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings)));
            using var client = factory.CreateClient();
            using (var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("gm", "GameMaster123!")))
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                    (await login.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            var start = (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
            // The farm map's own grass (Paths 22) is the server's grass from the start, once, four blades each.
            Assert.NotEmpty(start.FarmDebris);
            Assert.All(start.FarmDebris, d => { Assert.Equal("grass", d.Kind); Assert.Equal(4, d.Stage); });
            var again = (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
            Assert.Equal(start.FarmDebris.Length, again.FarmDebris.Length);

            async Task<GameSnapshot> Jump(int day)
            {
                using var response = await client.PostAsJsonAsync("/api/admin/day", new AdminDayRequest(Guid.NewGuid(), day));
                Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
                return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
            }

            // Summer 1: up to 20 x 5 (x2 in rain) tries; weeds are 674 in summer (getWeedForSeason's " summer").
            var summer = await Jump(29);
            Assert.NotEmpty(summer.FarmDebris);
            Assert.True(summer.FarmDebris.Length <= 700);
            Assert.Equal(summer.FarmDebris.Length, summer.FarmDebris.Select(d => (d.X, d.Y)).Distinct().Count());
            Assert.All(summer.FarmDebris.Where(d => d.Kind == "weed"), d => Assert.Equal(674, d.Index));
            Assert.All(summer.FarmDebris.Where(d => d.Kind == "stone"), d => Assert.Contains(d.Index, new[] { 343, 450 }));
            Assert.All(summer.FarmDebris.Where(d => d.Kind == "tree"), d => Assert.InRange(d.Stage, 0, 2));

            // Overnight (Farm.DayUpdate): new weeds, stones and twigs only grow beside old ones, and
            // grass patches are sown or spread; nothing is lost but what was replaced.
            async Task<GameSnapshot> Night(int day)
            {
                using var response = await client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day));
                Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
                return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
            }
            var night = await Night(30);
            var before = summer.FarmDebris.Select(d => (d.X, d.Y)).ToHashSet();
            var objects = summer.FarmDebris.Where(d => d.Kind is "weed" or "stone" or "twig").Select(d => (d.X, d.Y)).ToHashSet();
            Assert.True(night.FarmDebris.Length >= summer.FarmDebris.Length);
            foreach (var added in night.FarmDebris.Where(d => !before.Contains((d.X, d.Y)) && d.Kind is "weed" or "stone" or "twig"))
                Assert.Contains(objects, o => Math.Abs(o.X - added.X) <= 1 && Math.Abs(o.Y - added.Y) <= 1);
            Assert.All(night.FarmDebris.Where(d => d.Kind == "grass"), d => Assert.InRange(d.Stage, 0, 4));
            summer = night;

            // Cleared debris is gone for good.
            var target = summer.FarmDebris[0];
            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(target.X + 0.5f, -target.Y - 0.5f, 0, -1, "Farm"))).EnsureSuccessStatusCode();
            using (var cleared = await client.PostAsJsonAsync("/api/game/resources/clear",
                new NaturalResourceRequest(Guid.NewGuid(), "Farm", target.X, target.Y, target.Kind, false)))
            {
                Assert.True(cleared.IsSuccessStatusCode, await cleared.Content.ReadAsStringAsync());
                var after = (await cleared.Content.ReadFromJsonAsync<GameSnapshot>())!;
                Assert.DoesNotContain(after.FarmDebris, d => d.X == target.X && d.Y == target.Y);
                Assert.Equal(summer.FarmDebris.Length - 1, after.FarmDebris.Length);
            }

            // Winter: nothing spawns and grass dies.
            var fall = await Jump(57);
            var winter = await Jump(85);
            Assert.True(winter.FarmDebris.Length <= fall.FarmDebris.Length);
            Assert.DoesNotContain(winter.FarmDebris, d => d.Kind == "grass");
            Assert.Equal(fall.FarmDebris.Count(d => d.Kind != "grass"), winter.FarmDebris.Length);
            // A winter night adds no weeds, stones, twigs or grass. (The night's random event can still
            // drop a meteorite, 1%: Secrets.RandomFarmEvent; a grown wild tree still drops its seed,
            // 15%: Tree.dayUpdate spreads in every season, and nothing grows in winter.)
            var winterNight = await Night(86);
            static bool Counted(FarmDebrisState d) => d.Kind != "meteorite" && !(d.Kind == "tree" && d.Stage == 0);
            Assert.Equal(winter.FarmDebris.Count(Counted), winterNight.FarmDebris.Count(Counted));
            Assert.All(winterNight.FarmDebris.Where(d => d.Kind == "tree"),
                d => Assert.Equal(winter.FarmDebris.FirstOrDefault(w => w.X == d.X && w.Y == d.Y)?.Stage ?? 0, d.Stage));

            // Spring 1 of year two: the 40 + 40 extra tries and the grass on top of the usual 20.
            var spring = await Jump(113);
            Assert.True(spring.FarmDebris.Length > winterNight.FarmDebris.Length);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
