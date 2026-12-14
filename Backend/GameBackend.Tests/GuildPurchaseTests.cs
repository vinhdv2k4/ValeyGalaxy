using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Marlon's weapons cost gold: a farmer who cannot pay gets nothing.</summary>
[Collection("Database")]
public sealed class GuildPurchaseTests
{
    [Fact]
    public async Task AFarmerWithoutTheGoldCannotBuyAWeapon()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-guild-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "guild.db"), "GuildPurchaseTestsSecret_2026_LongEnough!");
            using var client = factory.CreateClient();
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("broke", "broke@example.com", "Password123!", "Password123!"));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                await db.PlayerStates.ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.Money, 0L).SetProperty(s => s.DeepestMineFloor, 120).SetProperty(s => s.InventoryJson, "[]"));
            }
            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(5.5f, -12.5f, 0, 1, "AdventureGuild"))).EnsureSuccessStatusCode();
            var stock = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ContentData", "AdventureGuildStock.json")));
            string weapon = stock.RootElement.GetProperty("offers")[0].GetProperty("itemId").GetString()!;

            var bought = await client.PostAsJsonAsync("/api/game/buy", new BuyRequest(Guid.NewGuid(), weapon, 1, "Marlon"));
            Assert.Equal(HttpStatusCode.BadRequest, bought.StatusCode);
            var state = (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
            Assert.Equal(0, state.Money);
            Assert.DoesNotContain(state.Inventory, s => s.ItemId == weapon);
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { }
        }
    }
}
