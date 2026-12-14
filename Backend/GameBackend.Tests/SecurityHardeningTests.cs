using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

[Collection("Database")]
public sealed class SecurityHardeningTests
{
    private const string TestSecret = "SecurityHardeningTestsSecret_2026_LongEnough!";

    [Fact]
    public async Task ConfiguredAdminNamesCannotBeRegistered()
    {
        await WithServer(new() { ["Admin:Usernames"] = "boss" }, async (_, client) =>
        {
            Assert.Equal(HttpStatusCode.Conflict, (await Register(client, "boss")).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await Register(client, "BOSS")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Register(client, "farmer")).StatusCode);
        });
    }

    [Fact]
    public async Task LogoutEverywhereEndsEverySessionOfTheAccount()
    {
        await WithServer(new(), async (_, client) =>
        {
            string first = await SignUp(client, "traveller");
            string second = await Login(client, "traveller");
            string third = await Login(client, "traveller");

            using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout-all");
            logout.Headers.Authorization = new AuthenticationHeaderValue("Bearer", second);
            Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(logout)).StatusCode);

            foreach (string token in new[] { first, second, third })
            {
                using var me = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
                me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(me)).StatusCode);
            }
        });
    }

    [Fact]
    public async Task EachAccountKeepsAtMostTenSessions()
    {
        await WithServer(new(), async (factory, client) =>
        {
            await SignUp(client, "busybody");
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            var sessions = scope.ServiceProvider.GetRequiredService<ISessionService>();
            var user = await db.Users.SingleAsync(u => u.UsernameKey == "BUSYBODY");
            for (int login = 0; login < 12; login++) await sessions.IssueSessionAsync(user);
            Assert.Equal(10, await db.Sessions.CountAsync(s => s.UserId == user.Id));
        });
    }

    [Fact]
    public async Task DaysCannotEndFasterThanTheConfiguredRealTime()
    {
        await WithServer(new() { ["Game:MinSecondsPerDay"] = "3600" }, async (_, client) =>
        {
            Authorize(client, await SignUp(client, "sleeper"));
            Assert.Equal(HttpStatusCode.OK, (await Advance(client, 2)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Advance(client, 3)).StatusCode);
        });
    }

    [Fact]
    public async Task MineGemsAndVisitsAreCappedPerDay()
    {
        await WithServer(new(), async (_, client) =>
        {
            Authorize(client, await SignUp(client, "miner"));
            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(5.5f, -5.5f, 0, 1, "5"))).EnsureSuccessStatusCode();

            // Each new visit number makes the same tile claimable again, up to 25 gems a day.
            for (int visit = 1; visit <= 25; visit++)
            {
                using var claim = await Collect(client, "object_60", visit);
                Assert.True(claim.IsSuccessStatusCode, $"visit {visit}: {await claim.Content.ReadAsStringAsync()}");
            }
            Assert.Equal(HttpStatusCode.BadRequest, (await Collect(client, "object_60", 26)).StatusCode);

            // Wood (already in the starter bag) is not a gem: it stops at 60 counted visits a day instead.
            for (int visit = 26; visit <= 60; visit++)
            {
                using var claim = await Collect(client, "wood", visit);
                Assert.True(claim.IsSuccessStatusCode, $"wood visit {visit}: {await claim.Content.ReadAsStringAsync()}");
            }
            Assert.Equal(HttpStatusCode.BadRequest, (await Collect(client, "wood", 61)).StatusCode);
            (await Collect(client, "wood", 60)).EnsureSuccessStatusCode();
        });
    }

    [Fact]
    public async Task MineChestsNeedTheFloorToHaveBeenReached()
    {
        await WithServer(new(), async (_, client) =>
        {
            Authorize(client, await SignUp(client, "teleporter"));
            // Reporting a position on floor 120 is not the same as having reached it.
            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(0.5f, -0.5f, 0, 1, "120"))).EnsureSuccessStatusCode();
            using var claim = await client.PostAsJsonAsync("/api/game/mine/treasure",
                new MineTreasureRequest(Guid.NewGuid(), 120));
            Assert.Equal(HttpStatusCode.BadRequest, claim.StatusCode);
            Assert.Contains("chưa xuống", await claim.Content.ReadAsStringAsync());
        });
    }

    [Fact]
    public async Task SavedSessionsCannotWindTheClockBackOrOverfillEnergy()
    {
        await WithServer(new(), async (_, client) =>
        {
            Authorize(client, await SignUp(client, "timetraveller"));
            Task<HttpResponseMessage> Save(int time, int stamina) => client.PostAsJsonAsync("/api/game/session",
                new PlayerSession(1, "Farm", 60.5f, -15.5f, 0, -1, time, stamina, 100));
            Assert.Equal(HttpStatusCode.OK, (await Save(1200, 200)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Save(800, 200)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Save(1300, 1000)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Save(1300, 200)).StatusCode);
        });
    }

    [Fact]
    public async Task ShopsOnlyTradeWithFarmersInsideThem()
    {
        await WithServer(new(), async (_, client) =>
        {
            Authorize(client, await SignUp(client, "remoteshopper"));
            Task Move(string location) => client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(5.5f, -20.5f, 0, 1, location));
            Task<HttpResponseMessage> Buy() => client.PostAsJsonAsync("/api/game/buy",
                new BuyRequest(Guid.NewGuid(), "seeds_parsnip", 1, "Pierre"));
            await Move("Mine");
            Assert.Equal(HttpStatusCode.BadRequest, (await Buy()).StatusCode);
            await Move("SeedShop");
            Assert.Equal(HttpStatusCode.OK, (await Buy()).StatusCode);
        });
    }

    private static Task<HttpResponseMessage> Collect(HttpClient client, string itemId, int visit) =>
        client.PostAsJsonAsync("/api/game/resources/collect",
            new CollectResourceRequest(Guid.NewGuid(), "5", 5, 5, itemId, 1, visit));

    private static Task<HttpResponseMessage> Advance(HttpClient client, int day) =>
        client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day));

    private static Task<HttpResponseMessage> Register(HttpClient client, string name) =>
        client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(name, name + "@example.com", "Password123!", "Password123!"));

    private static async Task<string> SignUp(HttpClient client, string name)
    {
        using var response = await Register(client, name);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>())!.Token;
    }

    private static async Task<string> Login(HttpClient client, string name)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(name, "Password123!"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>())!.Token;
    }

    private static void Authorize(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private static async Task WithServer(Dictionary<string, string?> settings,
        Func<Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>, HttpClient, Task> body)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-security-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "security.db"), TestSecret,
                builder => builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings)));
            using var client = factory.CreateClient();
            await body(factory, client);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
