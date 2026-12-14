using System;
using System.Linq;
using UnityEngine;

/// <summary>
/// ShopMenu's trading rules for every shop: barter rows (the desert trader), the sell list
/// (ShopMenu.setUpStoreForContext), shop recipes and Marlon's item recovery.
/// </summary>
public sealed partial class NpcShop
{
    /// <summary>"Marlon_Recovery": what was lost at the last knockout, bought back once.</summary>
    internal const string MarlonRecoveryShop = "MarlonRecovery";

    /// <summary>The shops that buy from the bag (ShopMenu.categoriesToSellHere, Marlon's guild gear).</summary>
    private static bool SellsToShop(string shop) =>
        shop is "Pierre" or "Marnie" or "Clint" or "Willy" or "Robin" or "Marlon";

    private int CountInBag(string itemId)
    {
        var bag = inventory?.GetComponent<OnlineGameState>()?.Snapshot?.inventory;
        if (bag == null) return 0;
        // Barter takes the item in any quality, as the server does (Farmer.getItemCount).
        int count = 0;
        foreach (var stack in bag)
            if (stack != null && ItemQuality.BaseId(stack.itemId) == itemId) count += stack.amount;
        return count;
    }

    /// <summary>ShopMenu draws the barter item and how many it takes next to the price.</summary>
    private void DrawTradeCost(Rect row, StockItem entry, Texture2D font, bool affordable)
    {
        var item = FindItem(entry.TradeItem);
        float right = row.xMax - (entry.Price > 0 ? 250f : 40f);
        string amount = "x" + entry.TradeAmount;
        float width = NpcBitmapText.GetStringWidth(amount, 3f);
        Color previous = GUI.color;
        if (!affordable) GUI.color = new Color(1f, 0.25f, 0.2f, 1f);
        DrawText(font, new Rect(right - width, row.y + 22f, width + 8f, 55f), amount, 3f);
        GUI.color = previous;
        if (item?.GetIcon() != null) DrawIcon(new Rect(right - width - 60f, row.y + 23f, 48f, 48f), item.GetIcon());
    }

    /// <summary>A cooking or crafting recipe sold in a shop: the dish's icon, named as its recipe.</summary>
    private static ItemData ResolveShopRecipe(string id)
    {
        if (!id.StartsWith("recipe_", StringComparison.Ordinal)) return null;
        string itemId = id.Substring("recipe_".Length);
        var dish = FindItem(itemId);
        if (dish == null) return null;
        var recipe = ScriptableObject.CreateInstance<ItemData>();
        recipe.itemId = id;
        recipe.displayName = "Công thức: " + ShopDisplayName(itemId, dish);
        recipe.description = dish.description;
        recipe.icon = dish.GetIcon();
        recipe.kind = PlayerItemKind.Material;
        recipe.maxStackSize = 1;
        return recipe;
    }

    /// <summary>Location.adventureShop: Shop / Recovery / Leave when items were lost at the last knockout.</summary>
    private static bool OpenGuildCounter(NpcActor actor, PlayerInventory playerInventory)
    {
        var lost = playerInventory?.GetComponent<OnlineGameState>()?.Snapshot?.itemsLostLastDeath;
        if (lost == null || lost.Length == 0) return Open("Marlon", actor, playerInventory, false);
        if (IsOpen || NpcConversation.IsOpen) return false;
        NpcConversation.ShowChoices("Hội Mạo Hiểm cần gì?", new (string, Action)[]
        {
            ("Cửa hàng", () => Open("Marlon", actor, playerInventory, false)),
            ("Tìm lại đồ đã mất", () => Open(MarlonRecoveryShop, actor, playerInventory, false)),
            ("Rời đi", () => { })
        });
        return true;
    }
}
