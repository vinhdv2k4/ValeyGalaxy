using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Rings, boots and hats go on and come off through /api/game/equip.</summary>
[Collection("Database")]
public sealed class EquipmentTests
{
    [Fact]
    public void OnlyMatchingItemsFitEachSlot()
    {
        Assert.True(EquipmentRules.Fits("leftRing", "object_516"));
        Assert.True(EquipmentRules.Fits("rightRing", "object_888"));
        Assert.False(EquipmentRules.Fits("leftRing", "object_388"));
        Assert.True(EquipmentRules.Fits("boots", "boot_504"));
        Assert.True(EquipmentRules.Fits("hat", "hat_0"));
        Assert.False(EquipmentRules.Fits("hat", "boot_504"));
    }

    [Fact]
    public async Task RingsSwapIntoTheBagAndComeOffAgain()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-equip-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "equip.db"),
                "EquipmentTestsSecret_2026_LongEnough!");
            using var client = factory.CreateClient();
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("ringbearer", "ring@example.com", "Password123!", "Password123!"));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                string bag = JsonSerializer.Serialize(new StackEntry[]
                {
                    new() { Slot = 0, ItemId = "object_516", Amount = 1 },
                    new() { Slot = 1, ItemId = "object_518", Amount = 1 },
                    new() { Slot = 2, ItemId = "wood", Amount = 5 },
                    new() { Slot = 3, ItemId = "boot_504", Amount = 1 }
                });
                await db.PlayerStates.ExecuteUpdateAsync(setters => setters.SetProperty(s => s.InventoryJson, bag));
            }

            var worn = await Equip(client, "leftRing", 0);
            Assert.Equal("object_516", worn.Equipment.LeftRing);
            Assert.DoesNotContain(worn.Inventory, s => s.ItemId == "object_516");

            // Putting the magnet ring on the same hand returns the glow ring to the freed slot.
            var swapped = await Equip(client, "leftRing", 1);
            Assert.Equal("object_518", swapped.Equipment.LeftRing);
            Assert.Equal("object_516", Assert.Single(swapped.Inventory, s => s.Slot == 1).ItemId);

            Assert.Equal("boot_504", (await Equip(client, "boots", 3)).Equipment.Boots);
            using (var refused = await client.PostAsJsonAsync("/api/game/equip", new EquipRequest(Guid.NewGuid(), "rightRing", 2)))
                Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

            var off = await Equip(client, "leftRing", -1);
            Assert.Null(off.Equipment.LeftRing);
            Assert.Contains(off.Inventory, s => s.ItemId == "object_518");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }

    private static async Task<GameSnapshot> Equip(HttpClient client, string slot, int from)
    {
        using var response = await client.PostAsJsonAsync("/api/game/equip", new EquipRequest(Guid.NewGuid(), slot, from));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
    }
}
