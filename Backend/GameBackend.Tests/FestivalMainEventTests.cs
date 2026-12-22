using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Luau soup (governorTaste), grange judging (judgeGrange) and the ice fishing contest.</summary>
[Collection("Database")]
public sealed class FestivalMainEventTests
{
    [Fact]
    public async Task SoupGrangeAndIceFollowTheOriginalRules()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-mainevents-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var settings = new Dictionary<string, string?> { ["Admin:Usernames"] = "gm", ["Admin:Password"] = "GameMaster123!" };
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "main.db"),
                "FestivalMainEventTestsSecret_2026_LongEnough!",
                builder => builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings)));
            using var client = factory.CreateClient();
            using (var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("gm", "GameMaster123!")))
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                    (await login.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            async Task SetDay(int day)
            {
                using var scope = factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                await db.PlayerStates.ExecuteUpdateAsync(s => s.SetProperty(p => p.GameDay, day).SetProperty(p => p.BagSize, 36));
            }
            async Task<GameSnapshot> Ok(Task<HttpResponseMessage> call)
            {
                using var response = await call;
                Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
                return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
            }
            Task<HttpResponseMessage> Act(string id, int day, string action, string location, int slot = -1, int x = 0,
                int[]? slots = null) =>
                client.PostAsJsonAsync("/api/game/events/action", new DailyEventRequest(Guid.NewGuid(), id, action, day,
                    location, 1000, false, null, slot, x, 0, slots));

            // The Luau: a Parsnip (35g, edibility 10) is a "2" soup (price > 20 and edibility >= 10).
            await SetDay(39);
            var withParsnip = await Ok(client.PostAsJsonAsync("/api/admin/item", new AdminItemRequest(Guid.NewGuid(), "object_24", 3)));
            int parsnip = withParsnip.Inventory.First(stack => stack.ItemId == "object_24").Slot;
            await Ok(Act("luau", 39, "visit", "Beach"));
            var soup = await Ok(Act("luau", 39, "activity", "Beach-Luau", parsnip));
            Assert.Equal(2, soup.DailyEvents.LuauScore);

            // The fair: one Parsnip alone scores 14 + 1 + 1 + 5 (vegetables) + 9 - 2 x 8 = 14, fourth place: 50 tokens.
            await SetDay(72);
            await Ok(Act("fair", 72, "visit", "Town"));
            // What is judged lies on the stand (Event.addItemToGrangeDisplay), and Lewis hands the tokens over when he is
            // talked to after the judging (Event.checkAction, grangeScore), not during it.
            await client.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(38.5f, -59.5f, 1, 0, "Town-Fair"));
            await Ok(Act("fair", 72, "grange_add", "Town-Fair", parsnip, -1));
            var judged = await Ok(Act("fair", 72, "activity", "Town-Fair"));
            Assert.Equal(14, judged.DailyEvents.FairScore);
            Assert.Equal(0, judged.DailyEvents.StarTokens);
            Assert.Equal(50, (await Ok(Act("fair", 72, "grange_prize", "Town-Fair"))).DailyEvents.StarTokens);
            Assert.Equal(50, (await Ok(Act("fair", 72, "grange_prize", "Town-Fair"))).DailyEvents.StarTokens);

            // The Festival of Ice: the result can only be handed in after the two minutes.
            await SetDay(92);
            await Ok(Act("ice_festival", 92, "visit", "Forest"));
            Assert.Equal(HttpStatusCode.BadRequest, (await Act("ice_festival", 92, "activity", "Forest-IceFestival", x: 6)).StatusCode);
            await Ok(Act("ice_festival", 92, "ice_start", "Forest-IceFestival"));
            Assert.Equal(HttpStatusCode.BadRequest, (await Act("ice_festival", 92, "activity", "Forest-IceFestival", x: 6)).StatusCode);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
