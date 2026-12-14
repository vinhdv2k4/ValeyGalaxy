using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// The Greenhouse's beds: closed until the Pantry's reward repairs it, then hoed, planted and
/// watered like the farm, in any season, outside the farm's tile limit.
/// </summary>
[Collection("Database")]
public sealed class GreenhouseFarmingTests
{
    // A bed tile in the middle of the greenhouse, and how the server stores it.
    private const int BedX = 8, BedY = 12;
    private static readonly int StoredX = GreenhouseSoil.ToStoredX(BedX), StoredY = GreenhouseSoil.ToStoredY(BedY);

    [Fact]
    public async Task TheRepairedGreenhouseGrowsCropsOutOfSeason()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-greenhouse-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var settings = new Dictionary<string, string?>
            {
                ["Admin:Usernames"] = "gm", ["Admin:Password"] = "GameMaster123!"
            };
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "greenhouse.db"),
                "GreenhouseFarmingTestsSecret_2026_LongEnough!",
                builder => builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings)));
            using var admin = factory.CreateClient();
            using (var login = await admin.PostAsJsonAsync("/api/auth/login", new LoginRequest("gm", "GameMaster123!")))
            {
                Assert.True(login.IsSuccessStatusCode, await login.Content.ReadAsStringAsync());
                admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                    (await login.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            }
            (await admin.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            async Task StandInGreenhouse() =>
                (await admin.PostAsJsonAsync("/api/world/presence/sync",
                    new WorldPlayerSyncRequest(BedX + 0.5f, -BedY - 0.5f + 1f, 0, -1, "Greenhouse"))).EnsureSuccessStatusCode();
            Task<HttpResponseMessage> Till(int x, int y) =>
                admin.PostAsJsonAsync("/api/game/farm/soil", new FarmSoilRequest(Guid.NewGuid(), x, y, false));

            // Still broken: nothing can be hoed inside.
            await StandInGreenhouse();
            using (var closed = await Till(StoredX, StoredY))
                Assert.Equal(HttpStatusCode.BadRequest, closed.StatusCode);

            // The Pantry restored today repairs it overnight.
            (await admin.PostAsJsonAsync("/api/admin/bundle", new AdminBundleRequest(Guid.NewGuid(), -1, true))).EnsureSuccessStatusCode();
            var today = (await admin.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
            (await admin.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), today.GameDay + 1)))
                .EnsureSuccessStatusCode();

            // Summer outside: parsnips (a spring crop) would never be allowed on the farm.
            using (var scope = factory.Services.CreateScope())
                await scope.ServiceProvider.GetRequiredService<GameDb>().PlayerStates
                    .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.GameDay, 29).SetProperty(s => s.RentDebt, 0L));
            (await admin.PostAsJsonAsync("/api/admin/item", new AdminItemRequest(Guid.NewGuid(), "seeds_parsnip", 5)))
                .EnsureSuccessStatusCode();

            await StandInGreenhouse();
            using (var tilled = await Till(StoredX, StoredY))
                Assert.True(tilled.IsSuccessStatusCode, await tilled.Content.ReadAsStringAsync());
            // The wooden border around the bed is not soil.
            using (var border = await Till(GreenhouseSoil.ToStoredX(3), StoredY))
                Assert.Equal(HttpStatusCode.BadRequest, border.StatusCode);

            var state = (await admin.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
            var seeds = state.Inventory.First(stack => stack.ItemId == "seeds_parsnip");
            using (var planted = await admin.PostAsJsonAsync("/api/game/farm/plant",
                       new PlantFarmCropRequest(Guid.NewGuid(), StoredX, StoredY, seeds.Slot, "seeds_parsnip")))
                Assert.True(planted.IsSuccessStatusCode, await planted.Content.ReadAsStringAsync());
            using (var watered = await admin.PostAsJsonAsync("/api/game/farm/water",
                       new WaterFarmCropRequest(Guid.NewGuid(), StoredX, StoredY)))
                Assert.True(watered.IsSuccessStatusCode, await watered.Content.ReadAsStringAsync());

            // The same request from the farm side does not reach the greenhouse's bed.
            (await admin.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(StoredX + 0.5f, -StoredY - 0.5f, 0, -1, "Farm"))).EnsureSuccessStatusCode();
            using (var fromFarm = await admin.PostAsJsonAsync("/api/game/farm/harvest",
                       new HarvestFarmCropRequest(Guid.NewGuid(), StoredX, StoredY)))
                Assert.Equal(HttpStatusCode.BadRequest, fromFarm.StatusCode);

            var crops = await admin.GetFromJsonAsync<FarmCropListResponse>("/api/game/farm/crops");
            var crop = Assert.Single(crops!.Crops);
            Assert.Equal((StoredX, StoredY), (crop.TileX, crop.TileY));
            Assert.True(crop.IsWatered);
            Assert.False(crop.IsDead);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
