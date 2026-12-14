using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

/// <summary>The admin calendar jump still applies the season change to the farm's crops.</summary>
[Collection("Database")]
public sealed class SeasonWitherTests
{
    [Fact]
    public async Task AdminJumpIntoAnotherSeasonWithersCrops()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-season-jump-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var settings = new Dictionary<string, string?>
            {
                ["Admin:Usernames"] = "gm", ["Admin:Password"] = "GameMaster123!"
            };
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "jump.db"),
                "SeasonWitherTestsSecret_2026_LongEnough!",
                builder => builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings)));
            using var admin = factory.CreateClient();
            using (var login = await admin.PostAsJsonAsync("/api/auth/login", new LoginRequest("gm", "GameMaster123!")))
            {
                Assert.True(login.IsSuccessStatusCode, await login.Content.ReadAsStringAsync());
                admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                    (await login.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            }
            (await admin.GetAsync("/api/game/state")).EnsureSuccessStatusCode();

            (await admin.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(5.5f, -5.5f, 0, -1, "Farm"))).EnsureSuccessStatusCode();
            (await admin.PostAsJsonAsync("/api/game/farm/soil",
                new FarmSoilRequest(Guid.NewGuid(), 5, 5, false))).EnsureSuccessStatusCode();
            var plant = await admin.PostAsJsonAsync("/api/game/farm/plant",
                new PlantFarmCropRequest(Guid.NewGuid(), 5, 5, 6, "seeds_parsnip"));
            Assert.True(plant.IsSuccessStatusCode, await plant.Content.ReadAsStringAsync());
            (await admin.PostAsJsonAsync("/api/game/farm/soil",
                new FarmSoilRequest(Guid.NewGuid(), 4, 5, false))).EnsureSuccessStatusCode();

            async Task<FarmCropListResponse> Farm() =>
                (await admin.GetFromJsonAsync<FarmCropListResponse>("/api/game/farm/crops"))!;

            // A jump inside spring changes nothing.
            (await admin.PostAsJsonAsync("/api/admin/day", new AdminDayRequest(Guid.NewGuid(), 20))).EnsureSuccessStatusCode();
            Assert.False(Assert.Single((await Farm()).Crops).IsDead);
            Assert.Equal(2, (await Farm()).Soil.Length);

            // Jumping to summer 1: the parsnip withers and keeps its soil.
            var jump = await admin.PostAsJsonAsync("/api/admin/day", new AdminDayRequest(Guid.NewGuid(), 29));
            Assert.True(jump.IsSuccessStatusCode, await jump.Content.ReadAsStringAsync());
            var summer = await Farm();
            Assert.True(Assert.Single(summer.Crops).IsDead);
            Assert.Contains(summer.Soil, tile => tile.TileX == 5 && tile.TileY == 5);

            // Jumping on to winter 1: HoeDirt.dayUpdate takes every crop off the soil outdoors.
            var winterJump = await admin.PostAsJsonAsync("/api/admin/day", new AdminDayRequest(Guid.NewGuid(), 85));
            Assert.True(winterJump.IsSuccessStatusCode, await winterJump.Content.ReadAsStringAsync());
            Assert.Empty((await Farm()).Crops);
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { }
        }
    }
}
