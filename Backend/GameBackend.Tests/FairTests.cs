using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Star tokens at the Stardew Valley Fair: bought, wagered, and spent on the Rarecrow.</summary>
[Collection("Database")]
public sealed class FairTests
{
    [Fact]
    public async Task TokensAreBoughtWageredAndSpentAtTheFair()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-fair-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "fair.db"),
                "FairTestsSecret_2026_LongEnough!");
            using var client = factory.CreateClient();
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("fairgoer", "fair@example.com", "Password123!", "Password123!"));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            const int fairDay = 72; // fall 16
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                await db.PlayerStates.ExecuteUpdateAsync(s => s.SetProperty(p => p.GameDay, fairDay).SetProperty(p => p.Money, 100_000L));
            }
            await client.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(12.5f, -54.5f, 1, 0, "Town-Fair"));
            Task<HttpResponseMessage> Act(string action, int x = 0, string? npc = null, string location = "Town-Fair") =>
                client.PostAsJsonAsync("/api/game/events/action", new DailyEventRequest(Guid.NewGuid(), "fair", action,
                    fairDay, location, 1000, false, npc, -1, x));
            async Task<GameSnapshot> Ok(Task<HttpResponseMessage> call)
            {
                using var response = await call;
                Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
                return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
            }

            // Booths need the fair entered first.
            Assert.Equal(HttpStatusCode.BadRequest, (await Act("tokens_buy", 10)).StatusCode);
            await Ok(Act("visit", location: "Town"));
            var bought = await Ok(Act("tokens_buy", 20));
            Assert.Equal(20, bought.DailyEvents.StarTokens);
            Assert.Equal(99_000, bought.Money);

            var spun = await Ok(Act("wheel", 5, "green"));
            Assert.Equal(spun.DailyEvents.WheelLanded == 1 ? 25 : 15, spun.DailyEvents.StarTokens);

            // TargetGame: 50 points pay (int)((50 * 2 - 30) / 10 * 2.5) * 2 = 34 tokens for 50g.
            // The 50g are paid on "Play" (Event.answerDialogue "slingshotGame"), and no score comes without it or too soon.
            Assert.Equal(HttpStatusCode.BadRequest, (await Act("slingshot_game", 50)).StatusCode);
            await Ok(Act("slingshot_start"));
            Assert.Equal(HttpStatusCode.BadRequest, (await Act("slingshot_game", 900)).StatusCode);
            await Task.Delay(2200);
            var shot = await Ok(Act("slingshot_game", 50));
            Assert.Equal(spun.DailyEvents.StarTokens + 34, shot.DailyEvents.StarTokens);
            Assert.Equal(spun.Money - 50, shot.Money);
            spun = shot;

            // The fortune teller: 100g, once a year.
            var told = await Ok(Act("fortune"));
            Assert.Equal(spun.Money - 100, told.Money);
            Assert.Equal(HttpStatusCode.BadRequest, (await Act("fortune")).StatusCode);
            spun = told;

            await Ok(Act("tokens_buy", 800));
            var offers = (await client.GetFromJsonAsync<ShopOfferList>("/api/game/shop/Festival:fair"))!.Offers;
            Assert.Contains(offers, offer => offer.ItemId == "big_craftable_110" && offer.Price == 800);
            var rarecrow = await Ok(client.PostAsJsonAsync("/api/game/buy",
                new BuyRequest(Guid.NewGuid(), "big_craftable_110", 1, "Festival:fair")));
            Assert.Contains(rarecrow.Inventory, stack => stack.ItemId == "big_craftable_110");
            Assert.Equal(spun.DailyEvents.StarTokens, rarecrow.DailyEvents.StarTokens); // 800 bought, 800 spent
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
