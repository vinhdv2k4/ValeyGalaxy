using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>The egg hunt is counted by the server: eggs must be picked near the farmer during the hunt.</summary>
[Collection("Database")]
public sealed class EggHuntTests
{
    [Fact]
    public async Task EggsAreCheckedByTheServer()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-egghunt-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "egg.db"),
                "EggHuntTestsSecret_2026_LongEnough!");
            using var client = factory.CreateClient();
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("egghunter", "egg@example.com", "Password123!", "Password123!"));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            const int eggDay = 13;
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                await db.PlayerStates.ExecuteUpdateAsync(s => s.SetProperty(p => p.GameDay, eggDay));
            }
            Task<HttpResponseMessage> Act(string action, string location = "Town-EggFestival", int x = 0, int y = 0) =>
                client.PostAsJsonAsync("/api/game/events/action", new DailyEventRequest(Guid.NewGuid(), "egg_festival",
                    action, eggDay, location, 1000, false, null, -1, x, y));

            (await Act("visit", "Town")).EnsureSuccessStatusCode();
            // No picking before the hunt starts.
            Assert.Equal(HttpStatusCode.BadRequest, (await Act("egg_pick", x: 21, y: 58)).StatusCode);
            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(21.5f, -57.5f, 0, -1, "Town-EggFestival"))).EnsureSuccessStatusCode();
            (await Act("egg_start")).EnsureSuccessStatusCode();
            // An egg across the map, or a tile with no egg, is refused; the one at the farmer's feet counts.
            Assert.Equal(HttpStatusCode.BadRequest, (await Act("egg_pick", x: 95, y: 51)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Act("egg_pick", x: 22, y: 58)).StatusCode);
            (await Act("egg_pick", x: 21, y: 58)).EnsureSuccessStatusCode();
            // The result cannot be claimed before the 52 seconds are up.
            Assert.Equal(HttpStatusCode.BadRequest, (await Act("activity")).StatusCode);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
