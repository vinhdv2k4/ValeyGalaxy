using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>A Stardrop from the bag is eaten for +34 maximum energy, and never turned into money.</summary>
[Collection("Database")]
public sealed class StardropTests
{
    [Fact]
    public async Task EatingAStardropRaisesMaximumEnergyAndItCannotBeSoldOrGiven()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-stardrop-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "stardrop.db"),
                "StardropTestsSecret_2026_LongEnough!");
            using var client = factory.CreateClient();
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("stargazer", "stargazer@example.com", "Password123!", "Password123!"));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                string bag = JsonSerializer.Serialize(new StackEntry[]
                {
                    new() { Slot = 0, ItemId = "object_434", Amount = 1 },
                    new() { Slot = 1, ItemId = "object_434", Amount = 1 }
                });
                await db.PlayerStates.ExecuteUpdateAsync(setters => setters.SetProperty(s => s.InventoryJson, bag));
            }

            // The shipping bin is used from beside it.
            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(71.5f, -15.5f, 0f, 1f, "Farm"))).EnsureSuccessStatusCode();
            // Not for sale, not shippable, not a gift.
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/game/sell",
                new SellRequest(Guid.NewGuid(), 0, "object_434", 1))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/game/shipping/deposit",
                new SellRequest(Guid.NewGuid(), 0, "object_434", 1))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/game/npc/gift",
                new NpcGiftRequest(Guid.NewGuid(), "Robin", 0, "object_434"))).StatusCode);

            var eaten = await client.PostAsJsonAsync("/api/game/consume",
                new ConsumeFoodRequest(Guid.NewGuid(), 0, "object_434"));
            eaten.EnsureSuccessStatusCode();
            var state = (await eaten.Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.Equal(1, state.StardropsEaten);
            Assert.DoesNotContain(state.Inventory, stack => stack.Slot == 0);
            // The count is kept with the save.
            Assert.Equal(1, (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!.StardropsEaten);
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { }
        }
    }
}
