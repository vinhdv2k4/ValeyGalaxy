using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

[Collection("Database")]
public sealed class JojaRouteTests
{
    [Fact]
    public async Task MembershipReplacesBundlesAndTheFormFinishesRoomsForGold()
    {
        var directory = Path.Combine(Path.GetTempPath(), "doan-joja-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var previousDatabase = Environment.GetEnvironmentVariable("GAME_DB_PATH");
        try
        {
            var database = Path.Combine(directory, "joja.db");
            Environment.SetEnvironmentVariable("GAME_DB_PATH", database);
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["GAME_DB_PATH"] = database,
                        ["SECURITY_HASH_SECRET"] = "JojaRouteTestsSecret_2026_MustBeLongEnough!"
                    }));
            });
            using var client = factory.CreateClient();
            string username = "member_" + Guid.NewGuid().ToString("N")[..8];
            var registered = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(
                username, username + "@example.com", "Password123!", "Password123!"));
            registered.EnsureSuccessStatusCode();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await registered.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString());
            await client.GetFromJsonAsync<GameSnapshot>("/api/game/state");
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var user = await db.Users.SingleAsync(u => u.Username == username);
                await db.PlayerStates.Where(s => s.UserId == user.Id)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Money, 60_000L));
            }
            async Task Edit(Action<PlayerState, PlayerProgress> change)
            {
                using var scope = factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var owner = await db.Users.SingleAsync(u => u.Username == username);
                var state = await db.PlayerStates.SingleAsync(s => s.UserId == owner.Id);
                var progress = PlayerProgress.FromJson(state.ProgressJson);
                change(state, progress);
                state.ProgressJson = JsonSerializer.Serialize(progress);
                await db.SaveChangesAsync();
            }
            async Task Stand(string location, float x, float y) =>
                (await client.PostAsJsonAsync("/api/world/presence/sync",
                    new WorldPlayerSyncRequest(x, y, 0, 1, location))).EnsureSuccessStatusCode();
            Task<HttpResponseMessage> Post(string path, int project = -1) =>
                client.PostAsJsonAsync(path, new JojaRequest(Guid.NewGuid(), project));

            // Morris's desk is at (21, 25) in JojaMart.
            await Stand("Town", 5f, -5f);
            Assert.Equal(HttpStatusCode.BadRequest, (await Post("/api/game/joja/join")).StatusCode);
            await Stand("JojaMart", 21.5f, -24.5f);
            Assert.Equal(HttpStatusCode.BadRequest, (await Post("/api/game/joja/project", 1)).StatusCode);
            // Morris introduces himself first, and sells no membership before Lewis has shown the old center.
            Assert.Equal(HttpStatusCode.BadRequest, (await Post("/api/game/joja/join")).StatusCode);
            (await Post("/api/game/joja/greet")).EnsureSuccessStatusCode();
            Assert.Equal(HttpStatusCode.BadRequest, (await Post("/api/game/joja/join")).StatusCode);
            await Edit((_, progress) => progress.DailyEvents["community_center"] = 1);
            var joined = await Post("/api/game/joja/join");
            joined.EnsureSuccessStatusCode();
            var member = (await joined.Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.Equal(55_000, member.Money);
            Assert.Contains("JojaMember", member.Milestones.Seen);
            // addMailForTomorrow: the form waits for the next day, then each order for the one before it.
            Assert.Contains("JojaMember", member.Milestones.MailForTomorrow!);
            Assert.Equal(HttpStatusCode.BadRequest, (await Post("/api/game/joja/form")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Post("/api/game/joja/project", 1)).StatusCode);
            await Edit((state, _) => state.GameDay++);
            var form = await (await Post("/api/game/joja/form")).Content.ReadFromJsonAsync<GameSnapshot>();
            Assert.Empty(form!.Milestones.MailForTomorrow!);
            Assert.Contains("joja_Begin", form.Dialogue!.Topics);

            // Minecarts (boiler room) costs 15,000g and finishes that room the Joja way.
            var minecarts = await Post("/api/game/joja/project", 1);
            minecarts.EnsureSuccessStatusCode();
            var bought = (await minecarts.Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.Equal(40_000, bought.Money);
            Assert.Contains(bought.Milestones.Rooms, room => room.Id == "boiler" && room.Done);
            Assert.Contains("joja_boiler", bought.Milestones.Seen);
            // Buying it again costs nothing; the Bus (40,000g) is still affordable, the next one is not.
            Assert.Equal(40_000, (await (await Post("/api/game/joja/project", 1)).Content
                .ReadFromJsonAsync<GameSnapshot>())!.Money);
            Assert.Equal(HttpStatusCode.BadRequest, (await Post("/api/game/joja/project", 0)).StatusCode);
            await Edit((state, _) => state.GameDay++);
            (await Post("/api/game/joja/project", 0)).EnsureSuccessStatusCode();
            await Edit((state, _) => state.GameDay++);
            Assert.Equal(HttpStatusCode.BadRequest, (await Post("/api/game/joja/project", 3)).StatusCode);
            // The theater is only offered after the warehouse ceremony, and then costs half a million.
            await Edit((state, _) => state.Money = 500_000);
            Assert.Equal(HttpStatusCode.BadRequest, (await Post("/api/game/joja/theater")).StatusCode);
            await Edit((_, progress) => progress.Milestones.Seen.Add("joja_opening"));
            var theater = (await (await Post("/api/game/joja/theater")).Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.Equal(0, theater.Money);
            Assert.Contains("ccMovieTheaterJoja", theater.Milestones.MailForTomorrow!);
            (await Post("/api/game/joja/theater")).EnsureSuccessStatusCode();

            // Members no longer donate to the Junimo bundles.
            await Stand("CommunityCenter", 14.5f, -24.5f);
            var donate = await client.PostAsJsonAsync("/api/game/bundles/donate",
                new BundleRequest(Guid.NewGuid(), 13, 0));
            Assert.Equal(HttpStatusCode.BadRequest, donate.StatusCode);
            Assert.Contains("Joja", await donate.Content.ReadAsStringAsync());
        }
        finally
        {
            Environment.SetEnvironmentVariable("GAME_DB_PATH", previousDatabase);
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch { }
        }
    }
}
