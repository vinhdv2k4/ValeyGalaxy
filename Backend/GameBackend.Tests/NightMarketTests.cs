using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>The Night Market (BeachNightMarket): open to walk in all day, stalls from 17:00.</summary>
[Collection("Database")]
public sealed class NightMarketTests
{
    [Fact]
    public async Task MarketBoatsSellAndStallsOpenAtFive()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-market-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "market.db"),
                "NightMarketTestsSecret_2026_LongEnough!");
            using var client = factory.CreateClient();
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("marketgoer", "market@example.com", "Password123!", "Password123!"));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            const int marketDay = 99; // winter 15, the first night
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                await db.PlayerStates.ExecuteUpdateAsync(s => s.SetProperty(p => p.GameDay, marketDay)
                    .SetProperty(p => p.Money, 100_000L).SetProperty(p => p.BagSize, 36));
            }
            Task<HttpResponseMessage> Act(string action, int time, string location = "Beach-NightMarket") =>
                client.PostAsJsonAsync("/api/game/events/action", new DailyEventRequest(Guid.NewGuid(), "night_market",
                    action, marketDay, location, time));
            async Task<GameSnapshot> Ok(Task<HttpResponseMessage> call)
            {
                using var response = await call;
                Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
                return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
            }

            // The Beach is the market all day, so walking in at noon works...
            await Ok(Act("visit", 1200, "Beach"));
            // ...but the gift giver waits for 17:00.
            Assert.Equal(HttpStatusCode.BadRequest, (await Act("coffee", 1200)).StatusCode);
            var coffee = await Ok(Act("coffee", 1700));
            Assert.Contains(coffee.Inventory, stack => stack.ItemId == "coffee");

            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(40.5f, -31.5f, 1, 0, "Beach-NightMarket"))).EnsureSuccessStatusCode();
            var magic = (await client.GetFromJsonAsync<ShopOfferList>("/api/game/shop/Festival:night_market.magic"))!.Offers;
            // Night one: Hat 39 for 5000g and seeds at twice their price.
            Assert.Contains(magic, offer => offer.ItemId == "hat_39" && offer.Price == 5000);
            Assert.Contains(magic, offer => offer.ItemId == "furniture_1796" && offer.Price == 15000);
            var traveler = (await client.GetFromJsonAsync<ShopOfferList>("/api/game/shop/Festival:night_market.traveler"))!.Offers;
            Assert.InRange(traveler.Length, 10, 14);
            Assert.All(traveler, offer => Assert.True(offer.Price >= 100));
            var again = (await client.GetFromJsonAsync<ShopOfferList>("/api/game/shop/Festival:night_market.traveler"))!.Offers;
            Assert.Equal(traveler.Select(o => o.ItemId), again.Select(o => o.ItemId));
            var boat = (await client.GetFromJsonAsync<ShopOfferList>("/api/game/shop/Festival:night_market"))!.Offers;
            Assert.NotEmpty(boat);

            var bought = await Ok(client.PostAsJsonAsync("/api/game/buy",
                new BuyRequest(Guid.NewGuid(), traveler[0].ItemId, 1, "Festival:night_market.traveler")));
            Assert.Equal(coffee.Money - traveler[0].Price, bought.Money);

            // The warper: 250g a trip.
            var warped = await Ok(Act("warper", 1800));
            Assert.Equal(bought.Money - 250, warped.Money);

            // The travelling merchant sells 1 (or 5) of each item a night.
            HttpStatusCode last = HttpStatusCode.OK;
            for (int i = 0; i < 6 && last == HttpStatusCode.OK; i++)
                last = (await client.PostAsJsonAsync("/api/game/buy",
                    new BuyRequest(Guid.NewGuid(), traveler[0].ItemId, 1, "Festival:night_market.traveler"))).StatusCode;
            Assert.Equal(HttpStatusCode.BadRequest, last);
            var left = (await client.GetFromJsonAsync<ShopOfferList>("/api/game/shop/Festival:night_market.traveler"))!.Offers;
            Assert.DoesNotContain(left, offer => offer.ItemId == traveler[0].ItemId);

            // The submarine dives for 1000g, once until it comes back up.
            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(3.5f, -8.5f, 0, -1, "Submarine"))).EnsureSuccessStatusCode();
            var dove = await Ok(Act("submarine", 1800, "Submarine"));
            Assert.Equal(HttpStatusCode.BadRequest, (await Act("submarine", 1800, "Submarine")).StatusCode);
            await Ok(Act("submarine_up", 1900, "Submarine"));
            Assert.True(dove.Money <= warped.Money - 1000);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
