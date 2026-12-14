using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Grandpa's keepsakes: handed over at 8 hearts, once; the ending needs all of them.</summary>
[Collection("Database")]
public sealed class GrandpaSecretTests
{
    [Fact]
    public async Task EightHeartsTalkHandsTheKeepsakeOverOnceAndTheEndingNeedsThemAll()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-grandpa-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "grandpa.db"),
                "GrandpaSecretTestsSecret_2026_LongEnough!");
            using var client = factory.CreateClient();
            const string username = "grandchild";
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest(username, "grandchild@example.com", "Password123!", "Password123!"));
            register.EnsureSuccessStatusCode();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);

            async Task<GameSnapshot> Talk(string npc)
            {
                using var response = await client.PostAsJsonAsync("/api/game/npc/talk",
                    new { requestId = Guid.NewGuid(), npc });
                Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
                return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
            }

            // Below 8 hearts: nothing.
            await SetFriendship("Lewis", GrandpaSecret.KeepsakePoints - 100);
            var early = await Talk("Lewis");
            Assert.Null(early.KeepsakeOffer);
            Assert.DoesNotContain(early.Inventory, stack => stack.ItemId == "keepsake_Lewis");

            // At 8 hearts: the keepsake goes into the bag, once.
            await SetFriendship("Lewis", GrandpaSecret.KeepsakePoints);
            var given = await Talk("Lewis");
            Assert.NotNull(given.KeepsakeOffer);
            Assert.True(given.KeepsakeOffer!.Received);
            Assert.Single(given.Inventory, stack => stack.ItemId == "keepsake_Lewis");
            Assert.Contains("Lewis", given.GrandpaKeepsakes);
            Assert.Equal(GrandpaSecret.Keepers.Length, given.GrandpaKeepsakesRequired.Length);
            var again = await Talk("Lewis");
            Assert.Null(again.KeepsakeOffer);
            Assert.Single(again.Inventory, stack => stack.ItemId == "keepsake_Lewis");

            // Keepsakes cannot be given away as gifts.
            var slot = again.Inventory.Single(stack => stack.ItemId == "keepsake_Lewis").Slot;
            using var gift = await client.PostAsJsonAsync("/api/game/npc/gift",
                new NpcGiftRequest(Guid.NewGuid(), "Lewis", slot, "keepsake_Lewis"));
            Assert.Equal(HttpStatusCode.BadRequest, gift.StatusCode);

            // The final choice waits for every keepsake.
            using var tooEarly = await client.PostAsJsonAsync("/api/game/grandpa/choose",
                new GrandpaChoiceRequest(Guid.NewGuid(), GrandpaSecret.GoodEnding));
            Assert.Equal(HttpStatusCode.BadRequest, tooEarly.StatusCode);

            async Task SetFriendship(string npc, int points)
            {
                using var scope = factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var user = await db.Users.SingleAsync(u => u.Username == username);
                var friend = await db.NpcFriendships.SingleOrDefaultAsync(f => f.UserId == user.Id && f.NpcName == npc);
                if (friend == null)
                {
                    friend = new NpcFriendship { UserId = user.Id, NpcName = npc };
                    db.NpcFriendships.Add(friend);
                }
                friend.Points = points;
                await db.SaveChangesAsync();
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }

    }
}
