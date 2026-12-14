using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Đạn được nạp vào túi của chạc ná; mỗi phát bắn lấy một viên từ túi.</summary>
[Collection("Database")]
public sealed class SlingshotTests
{
    [Fact]
    public async Task AmmoIsLoadedIntoTheSlingshotAndSpentFromIt()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-sling-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "sling.db"),
                "SlingshotTestsSecret_2026_LongEnough!");
            using var client = factory.CreateClient();
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("archer", "archer@example.com", "Password123!", "Password123!"));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            async Task SetBag(params StackEntry[] bag)
            {
                using var scope = factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                string json = JsonSerializer.Serialize(bag);
                await db.PlayerStates.ExecuteUpdateAsync(setters => setters.SetProperty(s => s.InventoryJson, json));
            }
            Task<HttpResponseMessage> Fire(string id) =>
                client.PostAsJsonAsync("/api/game/slingshot/fire", new ConsumeFoodRequest(Guid.NewGuid(), 0, id));
            Task<HttpResponseMessage> Load(int slot) =>
                client.PostAsJsonAsync("/api/game/slingshot/load", new LoadSlingshotRequest(Guid.NewGuid(), slot));
            async Task<GameSnapshot> Ok(Task<HttpResponseMessage> call)
            {
                var response = await call;
                response.EnsureSuccessStatusCode();
                return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
            }

            // Không mang chạc ná thì không nạp được.
            await SetBag(new StackEntry { Slot = 1, ItemId = "stone", Amount = 3 });
            Assert.Equal(HttpStatusCode.BadRequest, (await Load(1)).StatusCode);

            await SetBag(new StackEntry { Slot = 0, ItemId = "weapon_33", Amount = 1 },
                new StackEntry { Slot = 1, ItemId = "stone", Amount = 3 },
                new StackEntry { Slot = 2, ItemId = "stone", Amount = 2 },
                new StackEntry { Slot = 3, ItemId = "parsnip", Amount = 4 },
                new StackEntry { Slot = 4, ItemId = "object_421", Amount = 1 });
            // Chưa nạp thì không bắn được, dù túi đồ có đá.
            Assert.Equal(HttpStatusCode.BadRequest, (await Fire("stone")).StatusCode);

            var loaded = await Ok(Load(1));
            Assert.Equal(3, loaded.SlingshotAmmo!.Amount);
            Assert.DoesNotContain(loaded.Inventory, stack => stack.Slot == 1);
            // Cùng loại thì dồn vào túi đạn.
            Assert.Equal(5, (await Ok(Load(2))).SlingshotAmmo!.Amount);

            var shot = await Ok(Fire("stone"));
            Assert.Equal(4, shot.SlingshotAmmo!.Amount);
            Assert.Equal(HttpStatusCode.BadRequest, (await Fire("parsnip")).StatusCode);

            // Rau củ bắn được; nạp loại khác thì đá trả về đúng ô vừa lấy rau.
            var swapped = await Ok(Load(3));
            Assert.Equal("parsnip", swapped.SlingshotAmmo!.ItemId);
            Assert.Contains(swapped.Inventory, stack => stack.Slot == 3 && stack.ItemId == "stone" && stack.Amount == 4);
            // Hoa hướng dương không phải đạn.
            Assert.Equal(HttpStatusCode.BadRequest, (await Load(4)).StatusCode);

            var unloaded = await Ok(client.PostAsJsonAsync("/api/game/slingshot/unload", new BackpackRequest(Guid.NewGuid())));
            Assert.Null(unloaded.SlingshotAmmo);
            Assert.Contains(unloaded.Inventory, stack => stack.ItemId == "parsnip" && stack.Amount == 4);
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { }
        }
    }
}
