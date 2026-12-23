using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

/// <summary>Clint's geodes and tool upgrades, and Robin's house upgrade.</summary>
public static partial class GameStateEndpoints
{
    private static void MapTownServices(WebApplication app)
    {
        app.MapPost("/api/game/blacksmith/geode", async (HttpRequest request, SellRequest input,
            GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc => CrackGeode(doc, input, catalog)));

        app.MapPost("/api/game/blacksmith/upgrade", async (HttpRequest request, SellRequest input,
            GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc => OrderToolUpgrade(doc, input, catalog)));

        app.MapPost("/api/game/blacksmith/collect-upgrade", async (HttpRequest request, BackpackRequest input,
            GameDb db, IItemCatalog catalog) => await Change(request, db, input.RequestId, doc =>
            {
                if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "Blacksmith", 3, 14, 2.5f))
                    return "Hãy đứng ở quầy của Clint.";
                var order = doc.Progress.ToolUpgrade;
                if (order == null || doc.GameDay < order.ReadyDay) return GameErrors.ToolNotReady;
                int trashTier = Array.IndexOf(TrashCanIds, order.ItemId);
                if (trashTier >= 0)
                {
                    doc.Progress.TrashCanLevel = Math.Max(doc.Progress.TrashCanLevel, trashTier + 1);
                    doc.Progress.ToolUpgrade = null;
                    return null;
                }
                if (!catalog.TryGet(order.ItemId, out var item) ||
                    !CanAdd(doc.Inventory, order.ItemId, 1, item.MaxStack, doc.BagSize))
                    return "Hãy chừa chỗ trong túi đồ.";
                Add(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize);
                doc.Progress.ToolUpgrade = null;
                return null;
            }));

        // Clint's "your tool is ready" letter: read once from the farm mailbox.
        app.MapPost("/api/game/blacksmith/upgrade-mail", async (HttpRequest request, BackpackRequest input,
            GameDb db) => await Change(request, db, input.RequestId, doc =>
            {
                var order = doc.Progress.ToolUpgrade;
                if (order == null || doc.GameDay < order.ReadyDay) return "Thư chưa đến.";
                if (!order.MailRead) doc.Progress.ToolUpgrade = order with { MailRead = true };
                return null;
            }));

        app.MapPost("/api/game/robin/upgrade-house", async (HttpRequest request, BackpackRequest input,
            GameDb db) => await Change(request, db, input.RequestId, doc => OrderHouseUpgrade(doc)));
        app.MapPost("/api/game/robin/upgrade-town", async (HttpRequest request, BackpackRequest input,
            GameDb db) => await Change(request, db, input.RequestId, OrderCommunityUpgrade));
    }

    private static string? CrackGeode(StateDocument doc, SellRequest input, IItemCatalog catalog)
    {
        if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "Blacksmith", 3, 14, 2.5f))
            return "Hãy đứng ở quầy của Clint.";
        // GeodeMenu carries it on the cursor (slot -1); a slot of the bag works too.
        var held = input.Slot == -1 ? doc.Progress.HeldItem : null;
        var geode = input.Slot == -1 ? held : doc.Inventory.Find(stack => stack.Slot == input.Slot && stack.Amount > 0);
        if (geode?.ItemId != input.ItemId) geode = null;
        if (geode == null || geode.ItemId is not ("object_535" or "object_536" or "object_537" or "object_749" or "object_275"))
            return "Hãy chọn một viên geode.";
        if (ShopClosedReason(doc, "Clint") is string closed) return closed;
        const int fee = 25;
        if (doc.Money < fee) return "Bạn không đủ tiền.";
        int kind = int.Parse(geode.ItemId[7..]);
        (int index, int amount) = GeodeTreasure(doc, kind);
        // GeodeMenu.update: before anything for the museum was ever found (mail "artifactFound"), one from a geode is five stones instead.
        if (kind != 275 && doc.Progress.ArtifactsFound.Count == 0 && doc.Progress.MineralsFound.Count == 0 &&
            doc.Progress.LostBooksFound == 0 && GameObjectData.TryGet(index, out var found) && found.Type.Contains("Arch"))
            (index, amount) = (390, 5);
        string itemId = ObjectItemIds.ForIndex(index);
        if (!catalog.TryGet(itemId, out var item)) return "Phần thưởng geode không hợp lệ.";
        if (--geode.Amount == 0 && held == null) doc.Inventory.Remove(geode);
        if (!CanAdd(doc.Inventory, itemId, amount, item.MaxStack, doc.BagSize))
        {
            geode.Amount++;
            if (held == null && !doc.Inventory.Contains(geode)) doc.Inventory.Add(geode);
            return "Túi đồ đã đầy.";
        }
        if (held is { Amount: 0 }) doc.Progress.HeldItem = null;
        Add(doc.Inventory, itemId, amount, item.MaxStack, doc.BagSize);
        doc.Spend(fee, MoneyReason.Service);
        doc.Progress.GeodesCracked++;
        doc.GeodeReward = new(itemId, amount);
        return null;
    }

    // Data/ObjectInformation field 6 of the geodes and the Artifact Trove (1.5).
    private static readonly int[] GeodeMinerals = [538, 542, 548, 549, 552, 555, 556, 557, 558, 566, 568, 569, 571, 574, 576, 121];
    private static readonly int[] FrozenGeodeMinerals = [541, 544, 545, 546, 550, 551, 559, 560, 561, 564, 567, 572, 573, 577, 123];
    private static readonly int[] MagmaGeodeMinerals = [539, 540, 543, 547, 553, 554, 562, 563, 565, 570, 575, 578, 122];
    private static readonly int[] ArtifactTrove = [100, 101, 103, 104, 105, 106, 108, 109, 110, 111, 112, 113, 114, 115,
        116, 117, 118, 119, 120, 121, 122, 123, 124, 125, 166, 373, 797];

    /// <summary>Utility.getTreasureFromGeode, seeded by geodes cracked and the farm like the original.</summary>
    private static (int Index, int Amount) GeodeTreasure(StateDocument doc, int geode)
    {
        var random = new Random(unchecked(doc.Progress.GeodesCracked + ShopGameSeed(doc)));
        int skip = random.Next(1, 10);
        for (int i = 0; i < skip; i++) random.NextDouble();
        skip = random.Next(1, 10);
        for (int i = 0; i < skip; i++) random.NextDouble();
        (int, int) Treasure()
        {
            int[] list = geode switch
            {
                275 => ArtifactTrove,
                535 => GeodeMinerals,
                536 => FrozenGeodeMinerals,
                537 => MagmaGeodeMinerals,
                _ => [.. GeodeMinerals[..^1], .. FrozenGeodeMinerals[..^1], .. MagmaGeodeMinerals[..^1], 121, 122, 123]
            };
            int pick = list[random.Next(list.Length)];
            return geode == 749 && random.NextDouble() < 0.008 && doc.Progress.GeodesCracked > 15 ? (74, 1) : (pick, 1);
        }
        if (geode == 275 || random.NextDouble() >= 0.5) return Treasure();
        int stack = random.Next(3) * 2 + 1;
        if (random.NextDouble() < 0.1) stack = 10;
        if (random.NextDouble() < 0.01) stack = 20;
        if (random.NextDouble() < 0.5)
            return random.Next(4) switch
            {
                0 or 1 => (390, stack),
                2 => (330, 1),
                _ => geode switch { 535 => (86, 1), 536 => (84, 1), 749 => (82 + random.Next(3) * 2, 1), _ => (82, 1) }
            };
        return geode switch
        {
            535 => random.Next(3) switch { 0 => (378, stack), 1 => (doc.DeepestMineFloor > 25 ? 380 : 378, stack), _ => (382, stack) },
            536 => random.Next(4) switch { 0 => (378, stack), 1 => (380, stack), 2 => (382, stack), _ => (doc.DeepestMineFloor > 75 ? 384 : 380, stack) },
            _ => random.Next(5) switch { 0 => (378, stack), 1 => (380, stack), 2 => (382, stack), 3 => (384, stack), _ => (386, stack / 2 + 1) }
        };
    }

    private static string? OrderToolUpgrade(StateDocument doc, SellRequest input, IItemCatalog catalog)
    {
        if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "Blacksmith", 3, 14, 2.5f))
            return "Hãy đứng ở quầy của Clint.";
        if (ShopClosedReason(doc, "Clint") is string shut) return shut;
        if (doc.Progress.ToolUpgrade != null) return "Clint đang giữ một công cụ của bạn rồi.";
        if (input.ItemId == "trash_can")
        {
            int level = doc.Progress.TrashCanLevel;
            if (level >= 4) return "Thùng rác đã ở cấp cao nhất.";
            int cost = new[] { 1000, 2500, 5000, 12500 }[level];
            if (doc.Money < cost) return $"Bạn cần {cost}g.";
            if (!TakeItems(doc.Inventory, "object_" + (334 + level), 5)) return "Bạn cần đủ 5 thỏi cùng loại.";
            doc.Spend(cost, MoneyReason.ToolUpgrade);
            doc.Progress.ToolUpgrade = new(TrashCanIds[level], doc.GameDay + 2);
            return null;
        }
        var tool = doc.Inventory.Find(stack => stack.Slot == input.Slot && stack.ItemId == input.ItemId);
        if (tool == null) return "Hãy chọn một công cụ.";
        string[] tiers = { "", "Copper", "Steel", "Gold", "Iridium" };
        string[] toolTypes = { "Axe", "Pickaxe", "Hoe", "WateringCan" };
        string[] basicIds = { "axe", "pickaxe", "hoe", "watering_can" };
        for (int i = 0; i < toolTypes.Length; i++)
        for (int tier = 0; tier < tiers.Length - 1; tier++)
        {
            string current = tier == 0 ? basicIds[i] : "tool_" + tiers[tier] + toolTypes[i];
            if (current != tool.ItemId) continue;
            string upgraded = "tool_" + tiers[tier + 1] + toolTypes[i];
            if (!catalog.TryGet(upgraded, out _)) return "Không thể nâng cấp công cụ này.";
            int price = new[] { 2000, 5000, 10000, 25000 }[tier];
            if (doc.Money < price) return $"Bạn cần {price:N0}g.";
            string barId = "object_" + (334 + tier);
            if (!TakeItems(doc.Inventory, barId, 5))
                return $"Bạn cần 5 {new[] { "thỏi đồng", "thỏi sắt", "thỏi vàng", "thỏi iridium" }[tier]}.";
            doc.Inventory.Remove(tool);
            doc.Spend(price, MoneyReason.ToolUpgrade);
            doc.Progress.ToolUpgrade = new(upgraded, doc.GameDay + 2);
            return null;
        }
        return "Hãy chọn rìu, cuốc chim, cuốc hoặc bình tưới chưa đạt cấp Iridium.";
    }
}
