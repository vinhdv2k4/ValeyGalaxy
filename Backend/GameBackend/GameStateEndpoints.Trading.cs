using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

/// <summary>Buying from shops, selling, the shipping bin and backpack upgrades.</summary>
public static partial class GameStateEndpoints
{
    private static void MapTrading(WebApplication app)
    {
        app.MapGet("/api/game/shop/{shop}", async (string shop, HttpRequest request, GameDb db,
            IItemCatalog catalog) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            if (!IsKnownShop(shop)) return Results.NotFound();
            var doc = Decode(await Load(db, userId.Value));
            return Results.Ok(ShopOffers(doc, shop, catalog, request.Query["visit"]));
        });

        app.MapPost("/api/game/buy", async (HttpRequest request, BuyRequest input, GameDb db,
            IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (input.Shop is "Marlon" or "Robin" or "Marnie" && !AtMerchantCounter(doc.UserId, input.Shop))
                    return $"Hãy đứng ở quầy của {input.Shop}.";
                if (!IsKnownShop(input.Shop)) return "Cửa hàng không tồn tại.";
                if (!AtShop(doc.UserId, input.Shop)) return "Hãy vào cửa hàng để mua.";
                if (!FestivalShops.IsFestivalShop(input.Shop) && ShopClosedReason(doc, input.Shop!) is string closed)
                    return closed;
                if (input.BuyBack) return BuyBack(doc, input, catalog);
                if (input.Shop == "Robin" && input.ItemId?.StartsWith("recipe_", StringComparison.Ordinal) == true)
                    return BuyRobinRecipe(doc, input, catalog);
                if (input.Shop == "Willy" && input.ItemId?.StartsWith("rod_", StringComparison.Ordinal) == true)
                    return BuyFishingRod(doc, input.ItemId, catalog);
                if (input.Shop == FairShop) return BuyWithStarTokens(doc, input, catalog);
                if (!FestivalShops.IsFestivalShop(input.Shop)) return BuyFromShop(doc, input, catalog);
                if (DataShops.RecipeName(input.ItemId ?? "") is string recipe)
                {
                    // A booth recipe (the Flower Dance's Tub o' Flowers, Spirit's Eve's Jack-O-Lantern).
                    if (input.Amount != 1) return "Mỗi công thức chỉ học một lần.";
                    int recipePrice = MerchantStock(input.Shop!, doc, catalog).GetValueOrDefault(input.ItemId!);
                    if (recipePrice <= 0) return "Công thức này chưa được bán hoặc đã học.";
                    if (doc.Money < recipePrice) return "Bạn không đủ tiền.";
                    doc.Spend(recipePrice, MoneyReason.ShopPurchase);
                    doc.Progress.LearnedShopRecipes.Add(recipe);
                    return null;
                }
                if (input.Amount is < 1 or > 999 || !catalog.TryGet(input.ItemId ?? "", out var item))
                    return "Vật phẩm hoặc số lượng không hợp lệ.";
                int unitPrice = MerchantStock(input.Shop!, doc, catalog).GetValueOrDefault(item.Id);
                if (unitPrice <= 0) return "Cửa hàng này không bán món này.";
                // The travelling merchant's stock of 1 (or 5) per item and night.
                int remaining = TravelerRemaining(doc, input.Shop!, item.Id, catalog);
                if (remaining >= 0 && input.Amount > remaining)
                    return remaining == 0 ? "Món này đã hết hàng." : $"Chỉ còn {remaining} món.";
                long cost = (long)unitPrice * input.Amount;
                if (doc.Money < cost) return "Bạn không đủ tiền.";
                if (!CanAdd(doc.Inventory, input.ItemId!, input.Amount, item.MaxStack, doc.BagSize))
                    return GameErrors.BagFull;
                Add(doc.Inventory, input.ItemId!, input.Amount, item.MaxStack, doc.BagSize);
                doc.Spend(cost, MoneyReason.ShopPurchase);
                RecordTravelerPurchase(doc, input.Shop!, item.Id, input.Amount);
                return null;
            }));

        // The current bag tier selects the 2,000g or 10,000g upgrade.
        app.MapPost("/api/game/backpack", async (HttpRequest request, BackpackRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (doc.BagSize >= MaxBagSize) return "Ba lô đã được nâng cấp tối đa.";
                if (!AtShop(doc.UserId, "Pierre")) return "Hãy mua ba lô ở cửa hàng của Pierre.";
                if (ShopClosedReason(doc, "Pierre") is string closed) return closed;
                long price = doc.BagSize == 12 ? 2_000 : 10_000;
                if (doc.Money < price) return "Bạn không đủ tiền.";
                doc.Spend(price, MoneyReason.ShopPurchase);
                doc.BagSize += 12;
                return null;
            }));

        app.MapPost("/api/game/sell", async (HttpRequest request, SellRequest input, GameDb db,
            IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc =>
            {
                var stack = doc.Inventory.Find(s => s.Slot == input.Slot);
                if (stack == null || input.Amount < 1 || input.Amount > stack.Amount ||
                    string.IsNullOrEmpty(input.ItemId) || stack.ItemId != input.ItemId ||
                    !catalog.TryGet(stack.ItemId, out var item))
                    return "Vật phẩm hoặc số lượng không hợp lệ.";
                bool guild = input.Shop == "Marlon";
                if (guild && !AtMerchantCounter(doc.UserId, "Marlon")) return "Hãy đứng ở quầy của Marlon.";
                if (!guild && !AtShop(doc.UserId, input.Shop)) return "Hãy vào cửa hàng để bán.";
                if (!IsKnownShop(input.Shop) || FestivalShops.IsFestivalShop(input.Shop)) return "Ở đây không thu mua đồ.";
                if (ShopClosedReason(doc, input.Shop!) is string closed) return closed;
                if (!guild && IsGuildGear(item.Id)) return "Hãy bán trang bị này cho Marlon ở Hội Mạo Hiểm.";
                // ShopMenu.highlightItemToSell: each shop takes only its own categories.
                int unitPrice = ShopBuysFor(doc, input.Shop!, item, catalog, input.Amount);
                if (unitPrice <= 0) return guild ? "Marlon không thu mua món này." : "Cửa hàng này không thu mua món đó.";
                long proceeds = (long)unitPrice * input.Amount;
                if (doc.Money > MoneyLimit - proceeds) return "Số tiền đã đạt mức tối đa.";
                stack.Amount -= input.Amount;
                if (stack.Amount == 0) doc.Inventory.Remove(stack);
                CountMarketSale(doc, item.Id, input.Amount);
                doc.Gain(proceeds, MoneyReason.ShopSale);
                Earn(doc, proceeds);
                int homeGrown = CountSeasonSale(doc, item.Id, input.Amount, unitPrice);
                AfterSale(doc, input, item, unitPrice, homeGrown, catalog);
                return null;
            }));

        // Shippable objects are stored until the next game day.
        app.MapPost("/api/game/shipping/deposit", async (HttpRequest request,
            SellRequest input, GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (!ShippingRules.AtBin(doc.UserId) && !AtBuiltShippingBin(doc)) return "Hãy đứng cạnh thùng giao hàng.";
                var stack = doc.Inventory.Find(s => s.Slot == input.Slot);
                if (stack == null || input.Amount < 1 || input.Amount > stack.Amount ||
                    stack.ItemId != input.ItemId || !catalog.TryGet(stack.ItemId, out var item) ||
                    !item.CanShip)
                    return "Vật phẩm này không gửi bán được. Hãy kiểm tra lại túi đồ.";
                doc.Shipping.Add(new ShippingEntry(stack.ItemId, input.Amount, MarketPrice(doc, item, input.Amount, catalog)));
                CountMarketSale(doc, item.Id, input.Amount);
                doc.Progress.LastShippedTaken = false;
                stack.Amount -= input.Amount;
                if (stack.Amount == 0) doc.Inventory.Remove(stack);
                return null;
            }));

        // Farm.lastItemShipped: only the last stack shipped comes back, once.
        app.MapPost("/api/game/shipping/retrieve", async (HttpRequest request,
            BackpackRequest input, GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (!ShippingRules.AtBin(doc.UserId) && !AtBuiltShippingBin(doc)) return "Hãy đứng cạnh thùng giao hàng.";
                if (LastShipped(doc) == null) return "Không có món nào để lấy lại.";
                var last = doc.Shipping[^1];
                if (!catalog.TryGet(last.ItemId, out var item) ||
                    !CanAdd(doc.Inventory, last.ItemId, last.Amount, item.MaxStack, doc.BagSize))
                    return "Túi đồ đã đầy. Hãy chừa chỗ để lấy lại hàng.";
                Add(doc.Inventory, last.ItemId, last.Amount, item.MaxStack, doc.BagSize);
                CountMarketSale(doc, last.ItemId, -last.Amount);
                doc.Shipping.RemoveAt(doc.Shipping.Count - 1);
                doc.Progress.LastShippedTaken = true;
                return null;
            }));
    }

    /// <summary>Farm.lastItemShipped: the stack the bin's menu still offers back, or null.</summary>
    private static ShippingEntry? LastShipped(StateDocument doc) =>
        doc.Progress.LastShippedTaken || doc.Shipping.Count == 0 ? null : doc.Shipping[^1];

    private static Dictionary<string, int> MerchantStock(string shop, StateDocument doc, IItemCatalog catalog)
    {
        if (shop == "Willy") return FishShopStock(doc);
        if (FestivalShops.IsFestivalShop(shop)) return FestivalShopStock(doc, shop, catalog);
        if (shop == "Dwarf") return DwarfShopStock(catalog);
        int day = doc.GameDay;
        bool laterYear = day > 112;
        if (shop == "Clint")
            return new() { ["copper_ore"] = laterYear ? 150 : 75, ["iron_ore"] = laterYear ? 250 : 150,
                ["coal"] = laterYear ? 250 : 150, ["gold_ore"] = laterYear ? 750 : 400 };
        if (shop == "Marnie")
        {
            var stock = new Dictionary<string, int> { ["object_178"] = 50 };
            if (!doc.Inventory.Any(stack => stack.ItemId == "tool_MilkPail")) stock["tool_MilkPail"] = 1000;
            if (!doc.Inventory.Any(stack => stack.ItemId == "tool_Shears")) stock["tool_Shears"] = 1000;
            return stock;
        }
        if (shop == "Marlon")
            return GuildShopStock(doc, catalog);

        return CarpenterStock(doc, catalog);
    }
}
