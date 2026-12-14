using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Festival booths (Data/Shops "Festival_*") sell only during their festival, at the festival.</summary>
[Collection("Database")]
public sealed class FestivalShopTests
{
    [Fact]
    public void QualifiedIdsMapToCatalogIds()
    {
        Assert.Equal("big_craftable_36", FestivalShops.CatalogId("(BC)36"));
        Assert.Equal("furniture_1684", FestivalShops.CatalogId("(F)1684"));
        Assert.Equal("hat_39", FestivalShops.CatalogId("(H)39"));
        Assert.Equal("wood", FestivalShops.CatalogId("(O)388"));
        Assert.Null(FestivalShops.CatalogId("(WP)MoreWalls:19"));
    }

    [Fact]
    public void BoothRecipesAreListedApartFromTheirItemsUntilLearned()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-festrecipe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "recipe.db"),
                "FestivalShopTestsSecret_2026_LongEnough!");
            var catalog = factory.Services.GetRequiredService<IItemCatalog>();
            var flowerDance = DataShops.Stock("flower_dance", 24, catalog);
            Assert.Equal(250, flowerDance["big_craftable_108"]);
            Assert.Equal(1000, flowerDance["recipe_big_craftable_108"]);
            Assert.Equal("Tub o' Flowers", DataShops.RecipeName("recipe_big_craftable_108"));
            var spiritsEve = DataShops.Stock("spirits_eve", 83, catalog);
            Assert.Equal(750, spiritsEve["object_746"]);
            Assert.Equal(2000, spiritsEve["recipe_object_746"]);
            Assert.Equal("Jack-O-Lantern", DataShops.RecipeName("recipe_object_746"));
            Assert.DoesNotContain("recipe_object_746",
                DataShops.Stock("spirits_eve", 83, catalog, recipe => recipe == "Jack-O-Lantern").Keys);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task PierresEggFestivalBoothOpensOnlyAtTheFestival()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-festshop-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "fest.db"),
                "FestivalShopTestsSecret_2026_LongEnough!");
            using var client = factory.CreateClient();
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("eggbuyer", "egg@example.com", "Password123!", "Password123!"));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                await db.PlayerStates.ExecuteUpdateAsync(s => s.SetProperty(p => p.GameDay, 13).SetProperty(p => p.Money, 5000L));
            }
            Task Move(string location) => client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(12.5f, -54.5f, 1, 0, location));
            Task<ShopOfferList?> Stock() => client.GetFromJsonAsync<ShopOfferList>("/api/game/shop/Festival:egg_festival");

            await Move("Town");
            Assert.Empty((await Stock())!.Offers);

            await Move("Town-EggFestival");
            var offers = (await Stock())!.Offers;
            Assert.Contains(offers, offer => offer.ItemId == "big_craftable_36" && offer.Price == 400);
            using var buy = await client.PostAsJsonAsync("/api/game/buy",
                new BuyRequest(Guid.NewGuid(), "big_craftable_36", 1, "Festival:egg_festival"));
            Assert.True(buy.IsSuccessStatusCode, await buy.Content.ReadAsStringAsync());
            var snapshot = (await buy.Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.Equal(4600, snapshot.Money);
            Assert.Contains(snapshot.Inventory, stack => stack.ItemId == "big_craftable_36");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
