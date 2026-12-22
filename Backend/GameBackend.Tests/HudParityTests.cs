using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Parity module 24 (HUD): the toolbar's row shift, and food as the original's data has it.</summary>
[Collection("Database")]
public sealed class HudParityTests
{
    private const string TestSecret = "HudParityTestsSecret_2026_MustBeLongEnough!!";

    private static async Task<(HttpClient Client, Guid UserId)> SignIn(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        string name = "hud_" + Guid.NewGuid().ToString("N")[..8];
        var registration = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(name, name + "@example.com", "Password123!", "Password123!"));
        registration.EnsureSuccessStatusCode();
        var account = await registration.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            account.GetProperty("token").GetString());
        await client.GetFromJsonAsync<JsonElement>("/api/game/state");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDb>();
        return (client, await db.Users.Where(u => u.Username == name).Select(u => u.Id).SingleAsync());
    }

    private static async Task SetBag(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, Guid userId,
        int size, params StackEntry[] bag)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDb>();
        var state = await db.PlayerStates.SingleAsync(s => s.UserId == userId);
        state.BagSize = size;
        state.InventoryJson = JsonSerializer.Serialize(bag);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task ShiftToolbarTurnsTheBagByOneRow()
    {
        string directory = Path.Combine(Path.GetTempPath(), "stardew-hud-shift-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "game.db"), TestSecret);
            var (client, userId) = await SignIn(factory);
            async Task<(string, int)[]> Shift(bool right)
            {
                using var answer = await client.PostAsJsonAsync("/api/game/inventory/shift-toolbar",
                    new ShiftToolbarRequest(Guid.NewGuid(), right));
                Assert.True(answer.IsSuccessStatusCode, await answer.Content.ReadAsStringAsync());
                return (await answer.Content.ReadFromJsonAsync<GameSnapshot>())!.Inventory
                    .Select(s => (s.ItemId, s.Slot)).OrderBy(s => s.ItemId, StringComparer.Ordinal).ToArray();
            }

            StackEntry[] Bag() =>
            [
                new() { Slot = 0, ItemId = "object_16", Amount = 1 }, new() { Slot = 13, ItemId = "object_18", Amount = 2 },
                new() { Slot = 35, ItemId = "object_20", Amount = 3 }
            ];
            await SetBag(factory, userId, 36, Bag());
            // Farmer.shiftToolbar(true): the first row goes to the end.
            Assert.Equal(new[] { ("object_16", 24), ("object_18", 1), ("object_20", 23) }, await Shift(true));
            // Left Ctrl + Tab undoes it, then brings the last row to the front.
            Assert.Equal(new[] { ("object_16", 0), ("object_18", 13), ("object_20", 35) }, await Shift(false));
            Assert.Equal(new[] { ("object_16", 12), ("object_18", 25), ("object_20", 11) }, await Shift(false));

            // A bag with a single row has nothing to turn.
            await SetBag(factory, userId, 12, new StackEntry { Slot = 5, ItemId = "object_16", Amount = 1 });
            Assert.Equal(new[] { ("object_16", 5) }, await Shift(true));

            using var anonymous = await factory.CreateClient().PostAsJsonAsync("/api/game/inventory/shift-toolbar",
                new ShiftToolbarRequest(Guid.NewGuid(), true));
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        }
        finally { try { Directory.Delete(directory, true); } catch (IOException) { } }
    }

    [Fact]
    public async Task CookedFoodAndPoisonAreEaten()
    {
        string directory = Path.Combine(Path.GetTempPath(), "stardew-hud-food-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "game.db"), TestSecret);
            var catalog = factory.Services.GetRequiredService<IItemCatalog>();
            int Edibility(string id) => catalog.TryGet(id, out var item) ? item.Edibility : -1;
            // Fried Egg 20, Oil of Garlic 80, gold Fried Egg the same base; Pufferfish (-40) and wood add nothing to the farmer's energy.
            Assert.Equal((20, 80, 20, 0, 0), (Edibility("object_194"), Edibility("object_772"), Edibility("object_194@2"),
                Edibility("fish_128"), Edibility("object_388")));

            var (client, userId) = await SignIn(factory);
            await SetBag(factory, userId, 12, new StackEntry { Slot = 0, ItemId = "object_194", Amount = 2 },
                new StackEntry { Slot = 1, ItemId = "fish_128", Amount = 1 });
            using var egg = await client.PostAsJsonAsync("/api/game/consume", new ConsumeFoodRequest(Guid.NewGuid(), 0, "object_194"));
            Assert.True(egg.IsSuccessStatusCode, await egg.Content.ReadAsStringAsync());
            Assert.Equal(1, (await egg.Content.ReadFromJsonAsync<GameSnapshot>())!.Inventory.Single(s => s.Slot == 0).Amount);
            using var puffer = await client.PostAsJsonAsync("/api/game/consume", new ConsumeFoodRequest(Guid.NewGuid(), 1, "fish_128"));
            // Object.performUseAction refuses only what has edibility -300; poison makes the farmer sick (Farmer.doneEating).
            Assert.True(puffer.IsSuccessStatusCode, await puffer.Content.ReadAsStringAsync());
        }
        finally { try { Directory.Delete(directory, true); } catch (IOException) { } }
    }
}
