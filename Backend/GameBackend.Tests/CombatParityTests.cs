using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Parity of the server's combat rules with Ring.onMonsterSlay (Hot Java Ring), GameLocation.monsterDrop
/// and Slingshot.canThisBeAttached (1.5). Weapon damage itself is rolled on the client like the original's
/// local farmer; the server only grants what a kill drops.
/// </summary>
[Collection("Database")]
public sealed class CombatParityTests
{
    [Fact]
    public void HotJavaRingAddsCoffeeToTheDrops()
    {
        // Ring.onMonsterSlay(860), before monsterDrop: Coffee 25%, else a Triple Shot Espresso 10%.
        var slime = MonsterRules.Resolve("GreenSlime", 5)!;
        int Count(int rings, string id) => Enumerable.Range(0, 4000).Sum(seed =>
            MonsterRules.RollDrops(slime, "GreenSlime", 5, false, -1, false, false, 1, 1, 1, new Random(seed), false, rings)
                .Count(find => find.ItemId == id));
        Assert.Equal(0, Count(0, "object_395"));
        Assert.Equal(0, Count(0, "object_253"));
        Assert.InRange(Count(1, "object_395"), 880, 1120);
        Assert.InRange(Count(1, "object_253"), 220, 380);
        // Two Hot Java Rings roll twice.
        Assert.InRange(Count(2, "object_395"), 1800, 2200);
        // A monster carrying the floor's special item drops only that (MineShaft.monsterDrop).
        for (int seed = 0; seed < 50; seed++)
            Assert.Single(MonsterRules.RollDrops(slime, "GreenSlime", 5, true, -1, false, false, 3, 4, 1,
                new Random(seed), false, 2));
    }

    [Fact]
    public async Task SlingshotTakesOnlyTheOriginalsAmmoAndHotJavaDropsAfterAKill()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-combat-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "combat.db"),
            "CombatParityTestsSecret_2026_LongEnoughToSign");
        try
        {
            using var client = factory.CreateClient();
            using var registration = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("fighter", "fighter@example.com", "Password123!", "Password123!"));
            registration.EnsureSuccessStatusCode();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await registration.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            async Task SetBag(params StackEntry[] bag)
            {
                using var scope = factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var user = await db.Users.SingleAsync(u => u.Username == "fighter");
                var state = await db.PlayerStates.SingleAsync(s => s.UserId == user.Id);
                state.InventoryJson = JsonSerializer.Serialize(bag);
                state.GameDay = 6;
                state.BagSize = 36;
                await db.SaveChangesAsync();
            }
            Task<HttpResponseMessage> Load(int slot) =>
                client.PostAsJsonAsync("/api/game/slingshot/load", new LoadSlingshotRequest(Guid.NewGuid(), slot));

            // Slingshot.canThisBeAttached: 378-390 and 441, eggs, fruit and vegetables; Radioactive Ore is not ammo.
            await SetBag(new StackEntry { Slot = 0, ItemId = "weapon_32", Amount = 1 },
                new StackEntry { Slot = 1, ItemId = "object_909", Amount = 5 },
                new StackEntry { Slot = 2, ItemId = "object_441", Amount = 5 },
                new StackEntry { Slot = 3, ItemId = "object_176", Amount = 2 },
                new StackEntry { Slot = 4, ItemId = "object_860", Amount = 1 });
            Assert.Equal(HttpStatusCode.BadRequest, (await Load(1)).StatusCode);
            using (var explosive = await Load(2))
                Assert.True(explosive.IsSuccessStatusCode, await explosive.Content.ReadAsStringAsync());
            using (var egg = await Load(3))
                Assert.True(egg.IsSuccessStatusCode, await egg.Content.ReadAsStringAsync());

            // The Hot Java Ring worn: the server's drops for a kill include its coffee now and then.
            using (var equip = await client.PostAsJsonAsync("/api/game/equip", new EquipRequest(Guid.NewGuid(), "leftRing", 4)))
                Assert.True(equip.IsSuccessStatusCode, await equip.Content.ReadAsStringAsync());
            (await client.PostAsJsonAsync("/api/world/presence/sync",
                new { location = "12", x = 10.5f, y = 0.5f - 10, facingX = 0, facingY = -1 })).EnsureSuccessStatusCode();
            bool coffee = false;
            for (int kill = 0; kill < 60 && !coffee; kill++)
            {
                using var response = await client.PostAsJsonAsync("/api/game/mine/kill",
                    new MonsterKillRequest(Guid.NewGuid(), 12, "GreenSlime", 3, 11, 10, false));
                Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
                var snapshot = (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
                coffee = (snapshot.MineFinds ?? []).Any(find => find.ItemId is "object_395" or "object_253");
            }
            Assert.True(coffee);
        }
        finally
        {
            factory.Dispose();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
