using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>The desert bus ticket and Sandy's Oasis stock.</summary>
[Collection("Database")]
public sealed class DesertTests
{
    [Fact]
    public async Task BusRunsAfterTheVaultAndSandySellsByWeekday()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-desert-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "desert.db"),
                "DesertTestsSecret_2026_LongEnough!");
            using var client = factory.CreateClient();
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("traveler", "traveler@example.com", "Password123!", "Password123!"));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                await db.PlayerStates.ExecuteUpdateAsync(s => s.SetProperty(p => p.Money, 2000L).SetProperty(p => p.GameDay, 1));
            }
            Task Move(string location) => client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(17.5f, -12.5f, 0, 1, location));
            Task<HttpResponseMessage> Ticket() => client.PostAsJsonAsync("/api/game/bus/ticket", new BusTicketRequest(Guid.NewGuid()));

            await Move("BusStop");
            Assert.Equal(HttpStatusCode.BadRequest, (await Ticket()).StatusCode); // not repaired yet

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var state = await db.PlayerStates.SingleAsync();
                var progress = PlayerProgress.FromJson(state.ProgressJson);
                progress.Milestones.Rooms.Add("vault");
                string json = JsonSerializer.Serialize(progress);
                await db.PlayerStates.ExecuteUpdateAsync(s => s.SetProperty(p => p.ProgressJson, json));
            }
            using (var bought = await Ticket())
            {
                Assert.True(bought.IsSuccessStatusCode, await bought.Content.ReadAsStringAsync());
                Assert.Equal(1500, (await bought.Content.ReadFromJsonAsync<GameSnapshot>())!.Money);
            }
            await Move("Town");
            Assert.Equal(HttpStatusCode.BadRequest, (await Ticket()).StatusCode); // only at the bus stop

            // Day 1 is a Monday: Sandy's Monday special (object 88, coconut) is on sale, Tuesday's is not.
            var stock = (await client.GetFromJsonAsync<ShopOfferList>("/api/game/shop/Sandy"))!.Offers;
            Assert.Contains(stock, offer => offer.ItemId == "object_802" && offer.Price == 150);
            // Utility.AddStock(.., 200, 10) charges twice the given price.
            Assert.Contains(stock, offer => offer.ItemId == "object_88" && offer.Price == 400);
            Assert.DoesNotContain(stock, offer => offer.ItemId == "object_90");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
