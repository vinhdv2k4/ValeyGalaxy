using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>The Feast of the Winter Star: the secret friend takes the gift and the giver hands one back.</summary>
[Collection("Database")]
public sealed class WinterStarTests
{
    [Fact]
    public async Task SecretGiverGivesTheirOwnGift()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-winterstar-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "star.db"),
                "WinterStarTestsSecret_2026_LongEnough!");
            using var client = factory.CreateClient();
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("stargazer", "star@example.com", "Password123!", "Password123!"));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            const int starDay = 109; // winter 25
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                await db.PlayerStates.ExecuteUpdateAsync(s => s.SetProperty(p => p.GameDay, starDay)
                    .SetProperty(p => p.BagSize, 36));
            }
            var before = (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
            string recipient = before.DailyEvents.SecretRecipient;
            Assert.False(string.IsNullOrEmpty(recipient));
            Assert.Equal("", before.DailyEvents.SecretGift);
            var gift = before.Inventory.First(stack => stack.ItemId.StartsWith("seeds_", StringComparison.Ordinal));

            Task<HttpResponseMessage> Act(string action, string location, string? npc = null, int slot = -1) =>
                client.PostAsJsonAsync("/api/game/events/action", new DailyEventRequest(Guid.NewGuid(), "winter_star",
                    action, starDay, location, 1000, false, npc, slot));
            (await Act("visit", "Town")).EnsureSuccessStatusCode();
            using var exchange = await Act("activity", "Town-Christmas", recipient, gift.Slot);
            Assert.True(exchange.IsSuccessStatusCode, await exchange.Content.ReadAsStringAsync());
            var after = (await exchange.Content.ReadFromJsonAsync<GameSnapshot>())!;

            // Utility.getGiftFromNPC for the revealed giver, now in the farmer's bag.
            Assert.False(string.IsNullOrEmpty(after.DailyEvents.SecretGiver));
            Assert.NotEqual("", after.DailyEvents.SecretGift);
            Assert.True(after.DailyEvents.SecretGiftAmount >= 1);
            Assert.Contains(after.Inventory, stack => stack.ItemId == after.DailyEvents.SecretGift);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
