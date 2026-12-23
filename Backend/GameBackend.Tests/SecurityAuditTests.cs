using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Internet-exposure hardening: rate limits, brute force, body size, names, data leaks.</summary>
[Collection("Database")]
public sealed class SecurityAuditTests
{
    private const string TestSecret = "SecurityAuditTestsSecret_2026_LongEnough_Value!";
    private const string AddressHeader = "X-Test-Remote-Address";

    /// <summary>Gives each test request the client address named in a header, as Kestrel would.</summary>
    private sealed class TestAddressFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                if (IPAddress.TryParse(context.Request.Headers[AddressHeader].ToString(), out var address))
                    context.Connection.RemoteIpAddress = address;
                return nextMiddleware(context);
            });
            next(app);
        };
    }

    [Fact]
    public async Task MadeUpTokensCannotDodgeThePerAddressLimit()
    {
        await WithServer(async (_, client) =>
        {
            bool limited = false;
            for (int call = 0; call < 6000 && !limited; call++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, "/api/health");
                request.Headers.Add(AddressHeader, "203.0.113.50");
                // A fresh fake token each time used to get a fresh bucket each time.
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer",
                    Convert.ToHexString(Guid.NewGuid().ToByteArray()) + Convert.ToHexString(Guid.NewGuid().ToByteArray()));
                using var response = await client.SendAsync(request);
                limited = response.StatusCode == HttpStatusCode.TooManyRequests;
            }
            Assert.True(limited);

            // Another address is not affected.
            using var other = new HttpRequestMessage(HttpMethod.Get, "/api/health");
            other.Headers.Add(AddressHeader, "203.0.113.51");
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(other)).StatusCode);
        });
    }

    [Fact]
    public async Task ForgedForwardedForFromADirectClientIsIgnored()
    {
        await WithServer(async (_, client) =>
        {
            // A client that is not the local tunnel cannot pick its address with X-Forwarded-For:
            // the sign-up limit (10 a minute) still counts its real address.
            HttpStatusCode last = HttpStatusCode.OK;
            for (int attempt = 0; attempt < 11; attempt++)
            {
                using var request = Register("forger" + attempt, "198.51.100.20");
                request.Headers.Add("X-Forwarded-For", "192.0.2." + (attempt + 1));
                last = (await client.SendAsync(request)).StatusCode;
            }
            Assert.Equal(HttpStatusCode.TooManyRequests, last);

            // Through the local tunnel (loopback) the player's own address is the one counted.
            for (int attempt = 0; attempt < 11; attempt++)
            {
                using var request = Register("tunnelled" + attempt, "127.0.0.1");
                request.Headers.Add("X-Forwarded-For", "192.0.2." + (attempt + 50));
                Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);
            }
        });
    }

    [Fact]
    public async Task RepeatedWrongPasswordsLockTheNameFromEveryAddress()
    {
        await WithServer(async (_, client) =>
        {
            using (var register = Register("lockme", "198.51.100.30"))
                Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(register)).StatusCode);
            using (var register = Register("untouched", "198.51.100.31"))
                Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(register)).StatusCode);

            // Each guess from a different address, so only the per-name lock can stop them.
            for (int guess = 0; guess < LoginThrottle.MaxFailures; guess++)
                Assert.Equal(HttpStatusCode.Unauthorized,
                    (await client.SendAsync(Login("lockme", "WrongPassword1", $"192.0.2.{guess + 1}"))).StatusCode);

            // Even the right password is refused while the name is locked...
            Assert.Equal(HttpStatusCode.TooManyRequests,
                (await client.SendAsync(Login("lockme", "Password123!", "192.0.2.100"))).StatusCode);
            // ...a name that does not exist locks the same way (nothing to enumerate)...
            for (int guess = 0; guess < LoginThrottle.MaxFailures; guess++)
                await client.SendAsync(Login("nobody-here", "WrongPassword1", $"192.0.2.{guess + 120}"));
            Assert.Equal(HttpStatusCode.TooManyRequests,
                (await client.SendAsync(Login("nobody-here", "WrongPassword1", "192.0.2.200"))).StatusCode);
            // ...and other accounts are not affected.
            Assert.Equal(HttpStatusCode.OK,
                (await client.SendAsync(Login("untouched", "Password123!", "192.0.2.201"))).StatusCode);
        });
    }

    [Fact]
    public async Task OversizedBodiesAreRefusedAndRepliesCarrySecurityHeaders()
    {
        await WithServer(async (_, client) =>
        {
            string padding = new('a', 70 * 1024);
            using var huge = new StringContent($"{{\"identity\":\"{padding}\",\"password\":\"x\"}}", Encoding.UTF8, "application/json");
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await client.PostAsync("/api/auth/login", huge)).StatusCode);

            using var health = await client.GetAsync("/api/health");
            Assert.Equal("nosniff", health.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.Equal("DENY", health.Headers.GetValues("X-Frame-Options").Single());
            Assert.True(health.Headers.CacheControl?.NoStore);
        });
    }

    [Fact]
    public async Task TheLargestRealRequestsStayWellUnderTheBodyLimit()
    {
        await WithServer(async (_, client) =>
        {
            Authorize(client, await SignUp(client, "bigsender"));
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            // The client never uploads a save: every call names one action. The biggest bodies it
            // can send are the quest "seen" list (the server reads 64 keys of up to 64 characters),
            // a 36-slot daily-event pick and a full presence update.
            var keys = Enumerable.Range(0, 64).Select(i => $"quest_{i:00}_" + new string('k', 55)).ToArray();
            var questsViewed = JsonContent.Create(new QuestViewedRequest(Guid.NewGuid(), keys));
            await questsViewed.LoadIntoBufferAsync();
            Assert.True(questsViewed.Headers.ContentLength < HttpHardening.MaxRequestBodyBytes / 10);
            using (var response = await client.PostAsync("/api/game/quests/viewed", questsViewed))
                Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());

            var presence = JsonContent.Create(new WorldPlayerSyncRequest(5.5f, -20.5f, 0, 1, new string('L', 64),
                false, new string('h', 80), int.MaxValue, new string('a', 32), 1, 0, new string('i', 80), true, "hat_" + new string('9', 12)));
            await presence.LoadIntoBufferAsync();
            Assert.True(presence.Headers.ContentLength < HttpHardening.MaxRequestBodyBytes / 50);
            var dailyEvent = JsonContent.Create(new DailyEventRequest(Guid.NewGuid(), new string('e', 64), new string('a', 32), 1,
                new string('L', 64), 600, false, new string('n', 32), 35, 100, 100, Enumerable.Range(0, 36).ToArray()));
            await dailyEvent.LoadIntoBufferAsync();
            Assert.True(dailyEvent.Headers.ContentLength < HttpHardening.MaxRequestBodyBytes / 50);

            // A body just under the limit is still read (here a valid request padded with spaces).
            string padded = "{\"requestId\":\"" + Guid.NewGuid() + "\",\"keys\":[\"a\"]" +
                new string(' ', (int)HttpHardening.MaxRequestBodyBytes - 200) + "}";
            using var nearLimit = new StringContent(padded, Encoding.UTF8, "application/json");
            using (var response = await client.PostAsync("/api/game/quests/viewed", nearLimit))
                Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        });
    }

    [Theory]
    [InlineData("<color=red>Admin</color>")]
    [InlineData("Vinh​")]
    [InlineData("Bob‮evil")]
    [InlineData("Tab\tName")]
    public async Task FarmerNamesCannotCarryMarkupOrInvisibleCharacters(string name)
    {
        await WithServer(async (_, client) =>
        {
            Authorize(client, await SignUp(client, "namer"));
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/farmer", Farmer(name))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,
                (await client.PutAsJsonAsync("/api/farmer", Farmer("Vĩnh", farmName: name))).StatusCode);
            // Vietnamese letters with their marks are ordinary names.
            Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/farmer", Farmer("Vĩnh Nguyễn"))).StatusCode);
        });
    }

    [Fact]
    public async Task LandAuctionShowsTheFarmerNameNotTheLoginName()
    {
        await WithServer(async (factory, client) =>
        {
            Authorize(client, await SignUp(client, "secretlogin"));
            Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/farmer", Farmer("Public Farmer"))).StatusCode);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                await db.PlayerStates.ExecuteUpdateAsync(s => s.SetProperty(p => p.Money, 5000L));
            }
            var auction = (await client.GetFromJsonAsync<AuctionHallResponse>("/api/auction-hall"))!;
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var session = await db.AuctionSessions.SingleAsync();
                var floor = AuctionFloor.FromJson(session.FloorJson);
                (floor.OpensUtc, floor.EndsUtc, floor.Attended) = (DateTime.UtcNow.AddSeconds(-1), DateTime.UtcNow.AddSeconds(29), true);
                session.FloorJson = floor.ToJson();
                await db.SaveChangesAsync();
            }
            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(32.5f, -20.5f, 0, 1, TvEconomyEndpoints.AuctionHallLocation))).EnsureSuccessStatusCode();
            using var bid = await client.PostAsJsonAsync("/api/auction-hall/bid",
                new AuctionHallBidRequest(Guid.NewGuid(), auction.ParcelId, auction.MinimumBid));
            Assert.True(bid.IsSuccessStatusCode, await bid.Content.ReadAsStringAsync());
            var status = (await bid.Content.ReadFromJsonAsync<AuctionHallResponse>())!;
            Assert.Equal("Public Farmer", status.HighestBidder);
            Assert.DoesNotContain("secretlogin", await bid.Content.ReadAsStringAsync());
        });
    }

    [Fact]
    public async Task LandClaimsAreCappedAndLocationsChecked()
    {
        await WithServer(async (factory, client) =>
        {
            Authorize(client, await SignUp(client, "landgrabber"));
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/lands/claim",
                new ClaimPlotRequest("normal", "farm main<b>", 1, 1))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/lands/claim",
                new ClaimPlotRequest("normal", new string('x', 200), 1, 1))).StatusCode);

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var owner = await db.Users.SingleAsync(u => u.UsernameKey == "LANDGRABBER");
                for (int i = 0; i < LandPlotService.MaxPlotsPerOwner; i++)
                    db.LandPlots.Add(new PlayerLandPlot { Id = Guid.NewGuid(), OwnerId = owner.Id, FarmLocation = "farm_main",
                        TileX = i % 100, TileY = i / 100, SecureLookupHash = Guid.NewGuid().ToString("N") });
                await db.SaveChangesAsync();
            }
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/lands/claim",
                new ClaimPlotRequest("normal", "farm_main", 300, 300))).StatusCode);
        });
    }

    private static FarmerDto Farmer(string name, string farmName = "River") =>
        new(name, farmName, "Rain", 0, 0, 0, 0, 0, 1, 0, 0, 0);

    private static HttpRequestMessage Register(string name, string address)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/register")
        {
            Content = JsonContent.Create(new RegisterRequest(name, name + "@example.com", "Password123!", "Password123!"))
        };
        request.Headers.Add(AddressHeader, address);
        return request;
    }

    private static HttpRequestMessage Login(string name, string password, string address)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new LoginRequest(name, password))
        };
        request.Headers.Add(AddressHeader, address);
        return request;
    }

    private static async Task<string> SignUp(HttpClient client, string name)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(name, name + "@example.com", "Password123!", "Password123!"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>())!.Token;
    }

    private static void Authorize(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private static async Task WithServer(
        Func<Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>, HttpClient, Task> body)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-audit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "audit.db"), TestSecret,
                builder => builder.ConfigureServices(services =>
                    services.AddSingleton<IStartupFilter>(new TestAddressFilter())));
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
