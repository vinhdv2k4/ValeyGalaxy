using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Opens the merchant interface when the player interacts with a working shopkeeper.</summary>
public sealed partial class NpcShop : MonoBehaviour
{
    private readonly struct StockItem
    {
        public readonly string ItemId;
        public readonly int Price;
        /// <summary>How many are left (-1: unlimited), drawn on the icon like ShopMenu's stock digits.</summary>
        public readonly int Stock;
        /// <summary>Barter (the desert trader): this many of TradeItem are given instead of, or with, the gold.</summary>
        public readonly string TradeItem;
        public readonly int TradeAmount;
        /// <summary>ShopLocation's shelf: something the farmer sold here, sold back the next day.</summary>
        public readonly bool Shelf;
        public StockItem(string itemId, int price, int stock = -1, string tradeItem = null, int tradeAmount = 0, bool shelf = false)
        {
            ItemId = itemId; Price = price; Stock = stock;
            TradeItem = string.IsNullOrEmpty(tradeItem) ? null : tradeItem; TradeAmount = tradeAmount; Shelf = shelf;
        }
    }

    private static readonly Dictionary<string, (int sheetIndex, string name, int defaultPrice)> ItemCatalog = new(StringComparer.OrdinalIgnoreCase)
    {
        // Spring Seeds
        ["seeds_parsnip"] = (472, "Parsnip Seeds", 20),
        ["seeds_green_bean"] = (473, "Bean Starter", 60),
        ["seeds_cauliflower"] = (474, "Cauliflower Seeds", 80),
        ["seeds_potato"] = (475, "Potato Seeds", 50),
        ["seeds_tulip"] = (427, "Tulip Bulb", 20),
        ["seeds_kale"] = (477, "Kale Seeds", 70),
        ["seeds_jazz"] = (429, "Jazz Seeds", 30),
        ["seeds_garlic"] = (476, "Garlic Seeds", 40),
        ["seeds_rice"] = (273, "Rice Shoot", 40),

        // Summer Seeds
        ["seeds_melon"] = (479, "Melon Seeds", 80),
        ["seeds_tomato"] = (480, "Tomato Seeds", 50),
        ["seeds_blueberry"] = (481, "Blueberry Seeds", 80),
        ["seeds_pepper"] = (482, "Pepper Seeds", 40),
        ["seeds_wheat"] = (483, "Wheat Seeds", 10),
        ["seeds_radish"] = (484, "Radish Seeds", 40),
        ["seeds_poppy"] = (453, "Poppy Seeds", 100),
        ["seeds_spangle"] = (455, "Spangle Seeds", 50),
        ["seeds_hops"] = (302, "Hops Starter", 60),
        ["seeds_corn"] = (487, "Corn Seeds", 150),
        ["seeds_sunflower"] = (431, "Sunflower Seeds", 100),
        ["seeds_red_cabbage"] = (485, "Red Cabbage Seeds", 100),

        // Fall Seeds
        ["seeds_eggplant"] = (488, "Eggplant Seeds", 20),
        ["seeds_pumpkin"] = (490, "Pumpkin Seeds", 100),
        ["seeds_bok_choy"] = (491, "Bok Choy Seeds", 50),
        ["seeds_yam"] = (492, "Yam Seeds", 60),
        ["seeds_cranberry"] = (493, "Cranberry Seeds", 240),
        ["seeds_fairy"] = (425, "Fairy Seeds", 200),
        ["seeds_amaranth"] = (299, "Amaranth Seeds", 70),
        ["seeds_grape"] = (301, "Grape Starter", 60),
        ["seeds_artichoke"] = (489, "Artichoke Seeds", 30),

        // Year-Round & General Store Goods (All seasons including Winter)
        ["grass_starter"] = (297, "Grass Starter", 100),
        ["sugar"] = (245, "Sugar", 100),
        ["wheat_flour"] = (246, "Wheat Flour", 100),
        ["rice"] = (423, "Rice", 200),
        ["oil"] = (247, "Oil", 200),
        ["vinegar"] = (419, "Vinegar", 200),
        ["basic_fertilizer"] = (368, "Basic Fertilizer", 100),
        ["basic_retaining_soil"] = (370, "Basic Retaining Soil", 100),
        ["speed_gro"] = (465, "Speed-Gro", 100),
        ["cherry_sapling"] = (628, "Cherry Sapling", 3400),
        ["apricot_sapling"] = (629, "Apricot Sapling", 2000),
        ["orange_sapling"] = (630, "Orange Sapling", 4000),
        ["peach_sapling"] = (631, "Peach Sapling", 6000),
        ["pomegranate_sapling"] = (632, "Pomegranate Sapling", 6000),
        ["apple_sapling"] = (633, "Apple Sapling", 4000),
        ["bouquet"] = (458, "Bouquet", 200),

        // General merchant goods
        ["wood"] = (388, "Wood", 10),
        ["stone"] = (390, "Stone", 20),
        ["copper_ore"] = (378, "Copper Ore", 75),
        ["iron_ore"] = (380, "Iron Ore", 150),
        ["coal"] = (382, "Coal", 150),
        ["gold_ore"] = (384, "Gold Ore", 400),
        ["fishing_rod"] = (-1, "Fishing Rod", 500),
        ["coffee"] = (395, "Coffee", 300),
        ["spicy_eel"] = (226, "Spicy Eel", 350)
    };

    private static readonly Dictionary<string, string> ShopLocations = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Pierre"] = "SeedShop", ["Robin"] = "ScienceHouse",
        ["Clint"] = "Blacksmith", ["Willy"] = "FishShop",
        ["Marnie"] = "AnimalShop", ["Gus"] = "Saloon",
        ["Harvey"] = "Hospital", ["Sandy"] = "SandyHouse",
        ["Krobus"] = "Sewer", ["Dwarf"] = "Mine", ["Marlon"] = "AdventureGuild"
    };
    // Buildings-layer actions in the original shop maps.
    private static readonly Dictionary<string, Vector2Int[]> CounterTiles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Pierre"] = new Vector2Int[] { new(4, 18), new(5, 18) },
        ["Robin"] = new Vector2Int[] { new(8, 19) },
        ["Clint"] = new Vector2Int[] { new(3, 14) },
        ["Marlon"] = new Vector2Int[] { new(5, 12) },
        ["Willy"] = new Vector2Int[] { new(4, 5), new(5, 5), new(6, 5) },
        ["Marnie"] = new Vector2Int[] { new(12, 15), new(13, 15) },
        ["Gus"] = new Vector2Int[] { new(10, 19), new(11, 19), new(14, 19) },
        ["Harvey"] = new Vector2Int[] { new(5, 16), new(6, 16), new(7, 16) },
        ["Sandy"] = new Vector2Int[] { new(2, 6) }
    };

    private static NpcShop instance;
    private static Dictionary<string, ItemData> items;
    private NpcActor keeper;
    private string shopName;
    private bool backpackQuestion;
    private bool purchasePending;
    private int questionSelection;
    private PlayerInventory inventory;
    private FullInventoryMenuUI funds;
    private ToolbarUI toolbar;
    private bool toolbarWasActive;
    private string feedback;
    private string resaleHint;
    private ItemData resaleItem;
    private int resalePrice;
    private int firstStockIndex;
    private StockItem[] serverStock;
    /// <summary>ShopMenu.highlightItemToSell: what this shop buys from the bag, and for how much.</summary>
    private Dictionary<string, int> shopBuys;
    private static readonly int[] ToolUpgradePrices = { 2000, 5000, 10000, 25000 };
    private static readonly string[] ToolUpgradeTiers = { "Copper", "Steel", "Gold", "Iridium" };
    private bool confirmHouseUpgrade;
    private int openingVersion;

    private static readonly Rect ShopFrame = new(384, 373, 18, 18);
    private static readonly Rect StockRow = new(384, 396, 15, 15);
    private static readonly Rect GoldIcon = new(193, 373, 9, 10);
    private static readonly Rect PortraitFrame = new(603, 414, 74, 74);
    private static readonly Rect ScrollUp = new(421, 459, 11, 12);
    private static readonly Rect ScrollDown = new(421, 472, 11, 12);

    public static bool IsOpen => instance != null && instance.enabled;
    internal static void CloseMenu()
    {
        if (IsOpen) instance.Close();
    }

    public static bool TryOpen(Vector2? pointer, Vector3 playerPosition,
                               Vector2 facing, PlayerInventory playerInventory)
    {
        string location = LocationManager.Instance?.CurrentLocation?.LocationName;
        if (string.Equals(location, "SeedShop", StringComparison.OrdinalIgnoreCase) &&
            HitBackpack(pointer, playerPosition, facing))
        {
            return playerInventory.UnlockedSlots < 36 && Open("Pierre", null, playerInventory, true);
        }

        if (string.Equals(location, "JojaMart", StringComparison.OrdinalIgnoreCase) &&
            (HitActionTile(pointer, playerPosition, facing, 10, 24) ||
             HitActionTile(pointer, playerPosition, facing, 10, 25)))
            return Open("JojaMart", null, playerInventory, false);

        if (TryOpenPlace(location, pointer, playerPosition, facing, playerInventory)) return true;

        // GameLocation.performAction: each shop's Buildings-layer action tile, opened only while
        // its keeper stands where the original checks (openShopMenu, saloon, carpenters, ...).
        Vector2Int playerTile = NpcPathfinder.WorldToTile(playerPosition);
        foreach (var (shop, tiles) in CounterTiles)
        {
            if (!ShopLocations.TryGetValue(shop, out string workLocation) ||
                !string.Equals(location, workLocation, StringComparison.OrdinalIgnoreCase)) continue;
            foreach (Vector2Int tile in tiles)
            {
                // "Buy" needs the farmer on or below the tile's row, the others strictly below.
                bool below = shop is "Pierre" or "Willy" or "Sandy" ? playerTile.y >= tile.y : playerTile.y > tile.y;
                if (shop != "Harvey" && shop != "Marlon" && !below) continue;
                // Game1.pressActionButton: the cursor's tile first, then the tile the farmer faces, so
                // standing at the counter is enough (unless the cursor is on someone to talk to).
                if (!HitActionTile(pointer, playerPosition, facing, tile.x, tile.y) &&
                    !(pointer.HasValue && !PointerOnNpc(pointer.Value) &&
                      HitActionTile(null, playerPosition, facing, tile.x, tile.y))) continue;
                NpcActor keeper = FindKeeper(shop);
                if (shop == "Marlon") return OpenGuildCounter(keeper, playerInventory);
                if (keeper != null && KeeperServes(shop, keeper, tile, playerTile))
                    return OpenCounter(keeper, playerInventory);
                if (shop == "Harvey" && AnyoneServes(playerTile))
                    return Open("Harvey", keeper, playerInventory, false);
                string absent = AbsentKeeperLine(shop, keeper);
                if (absent == null) return false;
                NpcConversation.ShowNotice(absent);
                return true;
            }
        }

        // Krobus and the Dwarf trade when spoken to (Sewer.checkAction, NPC.checkAction).
        foreach (NpcActor actor in FindObjectsByType<NpcActor>(FindObjectsSortMode.None))
        {
            if (!actor.IsVisible || actor.DisplayName is not ("Krobus" or "Dwarf")) continue;
            if (!ShopLocations.TryGetValue(actor.DisplayName, out string workLocation) ||
                !string.Equals(location, workLocation, StringComparison.OrdinalIgnoreCase)) continue;
            if (((Vector2)actor.transform.position - (Vector2)playerPosition).sqrMagnitude > 2.2f * 2.2f) continue;
            if (pointer.HasValue ? !actor.ContainsPointer(pointer.Value) : Vector2.Dot(
                    ((Vector2)actor.transform.position - (Vector2)playerPosition).normalized, facing.normalized) < 0.35f)
                continue;
            return Open(actor.DisplayName, actor, playerInventory, false);
        }
        return false;
    }

    private static bool PointerOnNpc(Vector2 pointer)
    {
        foreach (NpcActor actor in FindObjectsByType<NpcActor>(FindObjectsSortMode.None))
            if (actor.IsVisible && actor.ContainsPointer(pointer)) return true;
        return false;
    }

    private static NpcActor FindKeeper(string shop)
    {
        foreach (NpcActor actor in FindObjectsByType<NpcActor>(FindObjectsSortMode.None))
            if (actor.IsVisible && actor.DisplayName == shop) return actor;
        return null;
    }

    /// <summary>Where each keeper has to stand for the counter to open (1.5 GameLocation).</summary>
    private static bool KeeperServes(string shop, NpcActor keeper, Vector2Int counter, Vector2Int player)
    {
        Vector2Int at = NpcPathfinder.WorldToTile(keeper.transform.position);
        return shop switch
        {
            "Pierre" => at == new Vector2Int(4, 17) && player.y > at.y,
            "Willy" => at.y < player.y,
            "Gus" => at.y == player.y - 1 || at.y == player.y - 2,
            "Marnie" => at == counter + new Vector2Int(0, -1),
            "Robin" => Vector2.Distance(at, counter) <= 3f,
            "Harvey" => at == player + new Vector2Int(0, -2) || at == player + new Vector2Int(-1, -2),
            _ => true // Clint, Sandy and Marlon: anywhere in their shop.
        };
    }

    /// <summary>HospitalShop: anyone (Harvey or Maru) behind the desk two tiles up.</summary>
    private static bool AnyoneServes(Vector2Int player)
    {
        foreach (NpcActor actor in FindObjectsByType<NpcActor>(FindObjectsSortMode.None))
        {
            if (!actor.IsVisible) continue;
            Vector2Int at = NpcPathfinder.WorldToTile(actor.transform.position);
            if (at == player + new Vector2Int(0, -2) || at == player + new Vector2Int(-1, -2)) return true;
        }
        return false;
    }

    /// <summary>The counter's message when nobody serves: Pierre always, Robin and Marnie on Tuesdays.</summary>
    private static string AbsentKeeperLine(string shop, NpcActor keeper)
    {
        bool tuesday = FarmDayClock.Instance != null && FarmDayClock.Instance.Date.DayOfSeason % 7 == 2;
        return shop switch
        {
            "Pierre" => "Không có ai trông quầy.",
            "Robin" when keeper == null && tuesday =>
                "Có một mẩu giấy dán trên quầy:^\"Đi tập thể dục nhịp điệu ở trung tâm, chiều mới về. -Robin\"",
            "Marnie" when keeper == null && tuesday =>
                "Có một mẩu giấy dán trên quầy:^\"Hôm nay cửa hàng đóng cửa. -Marnie\"",
            _ => null
        };
    }

    private static bool HitBackpack(Vector2? pointer, Vector3 playerPosition, Vector2 facing)
    {
        if (HitActionTile(pointer, playerPosition, facing, 7, 18)) return true;
        // The visible backpack is above its Buildings-layer action tile.
        return pointer.HasValue && new Rect(7f, -16.65f, 1f, 1.1f).Contains(pointer.Value) &&
            HitActionTile(null, playerPosition, Vector2.up, 7, 18);
    }

    internal static bool HitActionTile(Vector2? pointer, Vector3 playerPosition,
                                      Vector2 facing, int tileX, int tileY)
    {
        Vector2 center = NpcPathfinder.TileToWorld(new Vector2Int(tileX, tileY));
        Vector2 offset = center - (Vector2)playerPosition;
        if (offset.sqrMagnitude > 1.45f * 1.45f) return false;
        if (pointer.HasValue)
            return Mathf.Abs(pointer.Value.x - center.x) <= 0.55f &&
                   Mathf.Abs(pointer.Value.y - center.y) <= 0.55f;
        return Vector2.Dot(offset.normalized, facing.normalized) >= 0.35f;
    }

    public static int GetCurrentFunds()
    {
        var online = UnityEngine.Object.FindFirstObjectByType<OnlineGameState>();
        long money = online?.Snapshot?.money ?? 0;
        return money > int.MaxValue ? int.MaxValue : (int)money;
    }

    private static bool Open(string name, NpcActor actor, PlayerInventory playerInventory,
                             bool backpackOnly, BlacksmithMode mode = BlacksmithMode.Store, RanchPage ranch = RanchPage.None)
    {
        if (IsOpen || playerInventory == null) return false;
        GameAudio.Play("bigSelect");
        if (instance == null) instance = new GameObject("NPC Shop").AddComponent<NpcShop>();
        instance.keeper = actor;
        instance.festivalPortrait = null;
        instance.shopName = name;
        instance.backpackQuestion = backpackOnly;
        instance.purchasePending = false;
        instance.questionSelection = 0;
        instance.inventory = playerInventory;
        instance.funds = FullInventoryMenuUI.Instance ?? UnityEngine.Object.FindFirstObjectByType<FullInventoryMenuUI>(FindObjectsInactive.Include);
        instance.feedback = string.Empty;
        instance.firstStockIndex = 0;
        instance.serverStock = null;
        instance.shopBuys = null;
        instance.ResetBlacksmithMode(mode);
        instance.ResetRanch(ranch);
        instance.confirmHouseUpgrade = false;
        instance.toolbar = FindAnyObjectByType<ToolbarUI>();
        instance.toolbarWasActive = instance.toolbar != null && instance.toolbar.gameObject.activeSelf;
        if (instance.toolbarWasActive) instance.toolbar.gameObject.SetActive(false);
        instance.enabled = true;
        int version = ++instance.openingVersion;
        if (mode == BlacksmithMode.Store && ranch == RanchPage.None && UsesServerStock(name))
        {
            instance.feedback = "Đang tải cửa hàng...";
            instance.LoadServerStock(version);
        }
        return true;
    }

    private void LoadServerStock(int version, string successMessage = "")
    {
        var online = inventory?.GetComponent<OnlineGameState>();
        if (online == null) { feedback = "Hãy đăng nhập để mua đồ."; return; }
        online.LoadShop(shopName, (response, error) =>
        {
            if (!IsOpen || openingVersion != version) return;
            if (!string.IsNullOrEmpty(response?.closed))
            {
                Close();
                NpcConversation.ShowNotice(response.closed);
                return;
            }
            if (response?.offers == null) { feedback = error ?? "Không tải được cửa hàng."; return; }
            serverStock = response.offers.Select(offer => new StockItem(offer.itemId, offer.price, offer.stock,
                offer.tradeItem, offer.tradeAmount, offer.shelf)).ToArray();
            shopBuys = response.buys?.Where(sale => sale != null && sale.price > 0)
                .GroupBy(sale => sale.itemId).ToDictionary(group => group.Key, group => group.First().price);
            firstStockIndex = Mathf.Clamp(firstStockIndex, 0, Mathf.Max(0, serverStock.Length - 4));
            feedback = successMessage;
        });
    }

    private void Update()
    {
        if (ranchPage != RanchPage.None) { UpdateCarpenter(); return; }
        if (blacksmithMode != BlacksmithMode.Store)
        {
            UpdateBlacksmith();
            return;
        }
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || purchasePending) return;
        if (keyboard.escapeKey.wasPressedThisFrame) { Close(); return; }
        if (!backpackQuestion) return;
        if (keyboard.downArrowKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame)
            questionSelection = 1;
        if (keyboard.upArrowKey.wasPressedThisFrame || keyboard.wKey.wasPressedThisFrame)
            questionSelection = 0;
        if (keyboard.enterKey.wasPressedThisFrame || keyboard.eKey.wasPressedThisFrame)
        {
            if (questionSelection == 0) BuyBackpack();
            else Close();
        }
    }

    private void OnGUI()
    {
        if (shopName == null) { Close(); return; }
        GUI.depth = -50;
        if (backpackQuestion) { DrawBackpackQuestion(); return; }
        if (ranchPage == RanchPage.Buildings) { DrawCarpenter(); return; }
        if (ranchPage == RanchPage.Animals) { DrawAnimalShop(); return; }
        const float width = 1032f;
        const float height = 664f;
        float scale = Mathf.Min(1f, Screen.width / (width + 48f), Screen.height / (height + 48f));
        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.75f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = previous;
        var oldMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - width * scale) * 0.5f,
            (Screen.height - height * scale) * 0.5f, 0f), Quaternion.identity,
            new Vector3(scale, scale, 1f));
        try
        {
            Rect panel = new(0f, 0f, width, height);
            if (blacksmithMode == BlacksmithMode.Store) DrawShop(panel);
            else DrawBlacksmith(panel);
        }
        finally { GUI.matrix = oldMatrix; }
    }

    private void DrawShop(Rect box)
    {
        Texture2D cursors = StardewUiAtlas.Cursors;
        Texture2D font = StardewUiAtlas.FontBold;
        if (cursors == null) return;

        // Sale window (height - 256 + 36), four stock rows,
        // then a separate inventory window anchored at height - 256 + 40.
        StardewUiAtlas.DrawTextureBox(new Rect(0f, 0f, box.width, box.height - 220f),
            cursors, ShopFrame, Color.white);
        Rect close = new(box.width - 36f, -8f, 48f, 48f);
        StardewUiAtlas.DrawCursorsSprite(close, StardewUiAtlas.UpperRightCloseButtonRect);
        if (InvisibleButton(close)) { Close(); return; }

        StockItem[] stock = serverStock ?? Array.Empty<StockItem>();
        if (confirmHouseUpgrade)
            stock = new[] { new StockItem("__houseConfirm", FarmHouseLevels.NextUpgrade(inventory?.GetComponent<OnlineGameState>()?.Snapshot)?.Price ?? 0), new StockItem("__shop", 0) };
        if (stock.Length == 0 && (!UsesServerStock(shopName) || serverStock != null))
            DrawText(font, new Rect(84f, 200f, box.width - 168f, 42f),
                "Hết hàng", 2.2f);
        string tooltipTitle = null, tooltipBody = null;
        ItemData tooltipItem = null;
        int tooltipPrice = -1;
        for (int row = 0; row < 4; row++)
        {
            Rect bounds = new(16f, 16f + row * 96f, box.width - 32f, 94f);
            bool available = firstStockIndex + row < stock.Length;
            Event current = Event.current;
            bool hovered = current != null && bounds.Contains(current.mousePosition) && !purchasePending;
            StardewUiAtlas.DrawTextureBox(bounds, cursors, StockRow,
                !available ? new Color(1f, 1f, 1f, 0.55f) :
                hovered ? new Color(0.96f, 0.88f, 0.72f) : Color.white, 4f, false);
            if (!available) continue;

            StockItem entry = stock[firstStockIndex + row];
            bool isBackpack = entry.ItemId == "__backpack";
            bool isShop = entry.ItemId == "__shop";
            bool confirmHouse = entry.ItemId == "__houseConfirm";
            ItemData item = isBackpack ? null : FindItem(entry.ItemId);
            // ShopMenu: what the farmer cannot pay for is dimmed with its price in red (star tokens
            // at the fair are the server's to count).
            int cost = isBackpack ? BackpackPrice : entry.Price;
            long gold = inventory?.GetComponent<OnlineGameState>()?.Snapshot?.money ?? long.MaxValue;
            int traded = entry.TradeItem == null ? 0 : CountInBag(entry.TradeItem);
            bool affordable = isShop || confirmHouse || IsStarTokenShop || (cost <= 0 || gold >= cost) &&
                (entry.TradeItem == null || traded >= entry.TradeAmount);
            Color rowColor = GUI.color;
            if (!affordable) GUI.color = new Color(rowColor.r, rowColor.g, rowColor.b, rowColor.a * 0.55f);
            // Draws each item on its own small slot box.
            StardewUiAtlas.DrawTextureBox(new Rect(bounds.x + 20f, bounds.y + 7f, 80f, 80f), cursors,
                new Rect(296, 363, 18, 18), Color.white, 4f, false);
            if (item != null && item.GetIcon() != null)
                DrawIcon(new Rect(bounds.x + 28f, bounds.y + 15f, 64f, 64f), item.GetIcon());
            if (entry.Stock > 0)
                DrawText(font, new Rect(bounds.x + 70f, bounds.y + 58f, 40f, 30f), entry.Stock.ToString(), 2f);
            if (isBackpack)
                StardewUiAtlas.DrawCursorsSprite(new Rect(bounds.x + 38f, bounds.y + 17f, 43f, 56f),
                    inventory != null && inventory.UnlockedSlots >= 24
                        ? new Rect(268, 1436, 11, 13) : new Rect(257, 1436, 9, 13));
            string name = isBackpack ? inventory != null && inventory.UnlockedSlots >= 36
                    ? "Ba lô đã nâng cấp tối đa" : inventory != null && inventory.UnlockedSlots <= 12
                        ? "Ba lô lớn (24 ô)" : "Ba lô cao cấp (36 ô)"
                : isShop ? "Quay lại cửa hàng" :
                    confirmHouse ? FarmHouseLevels.NextUpgrade(inventory?.GetComponent<OnlineGameState>()?.Snapshot)?.Label ?? "Nhà đã nâng cấp tối đa" : ShopDisplayName(entry.ItemId, item);
            var weapon = item as MeleeWeaponData;
            DrawText(font, new Rect(bounds.x + 112f, bounds.y + 22f, 600f, 55f), name, 3f);
            if (hovered && !isShop && !confirmHouse)
            {
                tooltipTitle = name;
                var lines = new List<string>();
                if (!string.IsNullOrWhiteSpace(item?.description)) lines.Add(item.description);
                // Weapons, boots, rings and food list their stats as rows under the text.
                tooltipItem = isBackpack ? null : item;
                int shown = isBackpack ? BackpackPrice : entry.Price;
                // ShopMenu: the price sits at the bottom of the hover box with the coin.
                if (shown > 0 && !IsStarTokenShop) tooltipPrice = shown;
                else if (shown > 0) lines.Add($"Giá: {shown:N0}g");
                if (entry.TradeItem != null)
                    lines.Add($"Đổi: {entry.TradeAmount} {ShopDisplayName(entry.TradeItem, FindItem(entry.TradeItem))} (có {traded})");
                tooltipBody = string.Join("\n", lines);
            }
            int price = isBackpack ? BackpackPrice : entry.Price;
            if (price > 0)
            {
                string priceText = price.ToString();
                float priceWidth = NpcBitmapText.GetStringWidth(priceText, 3f);
                Color priceColor = GUI.color;
                if (!affordable) GUI.color = new Color(1f, 0.25f, 0.2f, 1f);
                DrawText(font, new Rect(bounds.xMax - 82f - priceWidth, bounds.y + 22f,
                    priceWidth + 8f, 55f), priceText, 3f);
                GUI.color = priceColor;
                // ShopMenu currency 1: star tokens at the fair; gold everywhere else.
                if (IsStarTokenShop) StardewUiAtlas.DrawCursorsSprite(new Rect(bounds.xMax - 58f, bounds.y + 34f, 32f, 32f), StarTokenIcon);
                else StardewUiAtlas.DrawCursorsSprite(new Rect(bounds.xMax - 58f, bounds.y + 32f, 36f, 40f), GoldIcon);
            }
            if (entry.TradeItem != null) DrawTradeCost(bounds, entry, font, affordable);
            GUI.color = rowColor;
            if (InvisibleButton(bounds) && !purchasePending)
            {
                if (!affordable && entry.TradeItem != null && traded < entry.TradeAmount)
                {
                    feedback = $"Bạn cần {entry.TradeAmount} {ShopDisplayName(entry.TradeItem, FindItem(entry.TradeItem))} để đổi.";
                    GameAudio.Play("cancel");
                }
                else if (!affordable)
                {
                    feedback = $"Bạn không đủ tiền: cần {cost:N0}g, đang có {gold:N0}g.";
                    GameAudio.Play("cancel");
                }
                else if (isBackpack) { backpackQuestion = true; questionSelection = 0; }
                else if (isShop)
                {
                    confirmHouseUpgrade = false;
                    firstStockIndex = 0;
                    feedback = "";
                }
                else if (confirmHouse) OrderHouseUpgrade();
                else Buy(entry, item);
            }
        }

        if (stock.Length > 4)
        {
            Rect up = new(box.width + 16f, 70f, 44f, 48f);
            Rect down = new(box.width + 16f, 384f, 44f, 48f);
            StardewUiAtlas.DrawCursorsSprite(up, ScrollUp);
            StardewUiAtlas.DrawCursorsSprite(down, ScrollDown);
            if (InvisibleButton(up)) firstStockIndex = Mathf.Max(0, firstStockIndex - 1);
            if (InvisibleButton(down)) firstStockIndex = Mathf.Min(stock.Length - 4, firstStockIndex + 1);
        }

        StardewUiAtlas.DrawMoneyBox(new Vector2(-36f, box.height - 196f), IsStarTokenShop ? StarTokens : GetCurrentFunds());
        resaleHint = null;
        DrawInventory(box, cursors);
        if (!string.IsNullOrEmpty(feedback))
            GameText.Draw(new Rect(40f, 396f, box.width - 120f, 44f), feedback, GameText.Face.Dialogue);

        if (KeeperPortrait != null && Screen.width >= 1600 &&
            PlayerPrefs.GetInt("GameMenu.ShowMerchantPortraits", 1) != 0)
        {
            StardewUiAtlas.DrawCursorsSprite(new Rect(-284f, 8f, 296f, 296f), PortraitFrame);
            DrawIcon(new Rect(-264f, 28f, 256f, 256f), KeeperPortrait);
            // The shopkeeper's line sits in a box under the portrait.
            string line = ShopkeeperLine(shopName);
            float height = GameText.MeasureHeight(line, 248f, GameText.Face.Dialogue) + 44f;
            var speech = new Rect(-284f, 312f, 296f, height);
            StardewUiAtlas.DrawTextureBox(speech, cursors, new Rect(384, 373, 18, 18), Color.white, 4f, false);
            GameText.Draw(new Rect(speech.x + 24f, speech.y + 20f, 252f, height - 24f), line, GameText.Face.Dialogue);
        }
        if (tooltipTitle != null)
            GameText.DrawTooltip(tooltipTitle, string.IsNullOrEmpty(tooltipBody) ? null : tooltipBody, box.width + 300f,
                box.height, GameText.ItemRows(tooltipItem), tooltipItem, tooltipPrice);
        else if (resaleHint != null)
            GameText.DrawTooltip(resaleHint, string.IsNullOrWhiteSpace(resaleItem?.description) ? null : resaleItem.description,
                box.width + 300f, box.height, GameText.ItemRows(resaleItem), resaleItem, resalePrice > 0 ? resalePrice : -1);
    }

    private static string ShopkeeperLine(string shop) => shop switch
    {
        "Pierre" => "Chào mừng đến tiệm tạp hóa! Hạt giống mùa này đều ở đây cả.",
        "Robin" => "Cần gỗ hay đá cho công trình mới không? Cứ chọn thoải mái nhé.",
        "Clint" => "Quặng, than... cứ lấy những gì cậu cần.",
        "Marnie" => "Cỏ khô và đồ cho vật nuôi đây. Chúng sẽ vui lắm đấy!",
        "Marlon" => "Đường xuống hầm mỏ nguy hiểm lắm. Trang bị cho đàng hoàng vào.",
        "Willy" => "Câu cá cần kiên nhẫn, và một cần câu tốt.",
        _ when IsFestivalShop(shop) => "Hàng lễ hội chỉ có hôm nay thôi, cứ xem thoải mái nhé!",
        "Gus" => "Đói bụng à? Quán lúc nào cũng có món ngon.",
        MarlonRecoveryShop => "Ta tìm thấy vài món đồ của cháu dưới hầm mỏ. Cháu chỉ được chuộc lại một món thôi.",
        "JojaMart" => "Cảm ơn quý khách đã mua sắm tại JojaMart!",
        "Harvey" => "Giữ gìn sức khỏe nhé. Có thuốc ở đây nếu bạn cần.",
        "Sandy" => "Chào cưng! Ghé Oasis xem đồ đẹp đi nào.",
        "Krobus" => "Tôi không làm hại ai đâu. Tôi chỉ bán đồ thôi.",
        "Dwarf" => "Muốn mua gì thì nói. Đừng đụng vào đồ của ta.",
        "Traveler" => "Hàng hiếm từ khắp nơi đây! Giá cả phải chăng!",
        "HatMouse" => "Mũ hay lắm! Đổi lấy vàng đi!",
        "DesertTrader" => "Ta không nhận vàng. Ta chỉ đổi hàng thôi.",
        "IceCream" => "Kem mát lạnh đây! Mùa hè mà không ăn kem thì phí lắm.",
        _ => "Cần gì cứ chọn nhé."
    };

    private void DrawInventory(Rect shop, Texture2D cursors, bool allowSales = true)
    {
        const int columns = 12;
        const float slotSize = 64f;
        const float rowGap = 4f;
        float left = shop.width - columns * slotSize - 32f;
        float top = shop.height - 216f;
        var panel = new Rect(left - 24f, top, columns * slotSize + 56f, shop.height - 428f);
        StardewUiAtlas.DrawTextureBox(panel, cursors, ShopFrame, Color.white);
        if (inventory == null) return;
        var online = inventory.GetComponent<OnlineGameState>();
        bool guild = shopName == "Marlon";
        bool sells = allowSales && SellsToShop(shopName);

        for (int index = 0; index < PlayerInventory.MaxCapacity; index++)
        {
            int column = index % columns;
            int row = index / columns;
            Rect rect = new(left + column * slotSize, top + 28f + row * (slotSize + rowGap), slotSize, slotSize);
            StardewUiAtlas.DrawMenuTilesSprite(rect, StardewUiAtlas.SlotNormalRect);
            if (index >= inventory.UnlockedSlots)
            {
                StardewUiAtlas.DrawMenuTilesSprite(rect, StardewUiAtlas.SlotLockedRect, new Color(1f, 1f, 1f, 0.5f));
                continue;
            }
            if (inventory.GetSlot(index) is not InventorySlot item || item.IsEmpty) continue;
            string itemId = item.itemData?.itemId;
            int salePrice = !sells || itemId == null ? 0 : shopBuys != null ? shopBuys.GetValueOrDefault(itemId)
                : guild ? online?.Snapshot?.guildResale?.FirstOrDefault(offer => offer.itemId == itemId)?.price ?? 0 : 0;
            if (rect.Contains(Event.current.mousePosition) && !purchasePending)
            {
                // ShopMenu: hovering your own item shows what the shop pays, at the bottom with the coin.
                resaleHint = ShopDisplayName(itemId, item.itemData);
                resaleItem = item.itemData;
                resalePrice = salePrice;
            }
            Sprite icon = item.inventoryIcon != null ? item.inventoryIcon : item.itemData?.GetIcon();
            Color color = GUI.color;
            // ShopMenu greys out what this shop will not buy.
            if (sells && salePrice == 0) GUI.color *= new Color(1f, 1f, 1f, 0.45f);
            if (icon != null) DrawIcon(new Rect(rect.x + 8f, rect.y + 8f, 48f, 48f), icon);
            StardewUiAtlas.DrawStackCount(rect, item.amount, item.itemData?.itemId);
            GUI.color = color;
            if (sells && !confirmHouseUpgrade && !purchasePending && salePrice > 0 && InvisibleButton(rect))
            {
                if (online != null && online.Snapshot != null)
                {
                    purchasePending = true;
                    void Finished(string error)
                    {
                        purchasePending = false;
                        feedback = error ?? $"Đã bán với giá {salePrice:N0}g.";
                        if (error == null) GameAudio.Play("sell");
                        if (error == null) LoadServerStock(openingVersion, feedback);
                    }
                    online.Sell(index, itemId, 1, Finished, shopName);
                }
                else feedback = "Không thể bán khi chưa đăng nhập.";
            }
        }
    }

    /// <summary>The scroll font for plain Latin text; names with Vietnamese letters use dialogueFont.</summary>
    private static void DrawText(Texture2D font, Rect bounds, string value, float scale)
    {
        value = NpcNames.Localize(value);
        if (IsLatinSpriteText(value)) NpcBitmapText.Draw(font, bounds, value, scale);
        else GameText.Draw(bounds, value, GameText.Face.Dialogue, shadow: false);
    }

    private static bool InvisibleButton(Rect bounds)
    {
        bool pressed = GUI.Button(bounds, GUIContent.none, GUIStyle.none);
        if (pressed) GameAudio.Play("smallSelect");
        return pressed;
    }

    private int BackpackPrice => inventory == null || inventory.UnlockedSlots >= 36 ? 0 :
        inventory.UnlockedSlots <= 12 ? 2000 : 10000;

    private void DrawBackpackQuestion()
    {
        Texture2D font = StardewUiAtlas.FontBold;
        if (font == null || StardewUiAtlas.Cursors == null) return;
        float width = Mathf.Min(1200f, Screen.width - 96f);
        float height = 320f;
        Rect box = new((Screen.width - width) * 0.5f,
            Screen.height - height - 64f, width, height);
        StardewUiAtlas.DrawStardewDialogueBox(box);
        if (BackpackPrice == 0)
        {
            DrawText(font, new Rect(box.x + 24f, box.y + 25f, box.width - 48f, 54f),
                "Ba lô của bạn đã được nâng cấp tối đa.", 2.5f);
            if (DrawQuestionOption(font, new Rect(box.x + 20f, box.y + 126f,
                    box.width - 40f, 56f), "(Rời đi)", true)) Close();
            return;
        }
        int next = inventory.UnlockedSlots + 12;
        DrawText(font, new Rect(box.x + 24f, box.y + 20f, box.width - 48f, 72f),
            $"Nâng cấp ba lô lên {next} ô?", 3f);
        Rect purchase = new(box.x + 20f, box.y + 116f, box.width - 40f, 56f);
        Rect cancel = new(box.x + 20f, box.y + 184f, box.width - 40f, 56f);
        if (DrawQuestionOption(font, purchase,
                purchasePending ? "Đang mua..." : $"Mua ({BackpackPrice}g)",
                questionSelection == 0) && !purchasePending)
            BuyBackpack();
        if (DrawQuestionOption(font, cancel, "(Để sau)", questionSelection == 1) &&
            !purchasePending) Close();
        if (!string.IsNullOrEmpty(feedback))
            DrawText(font, new Rect(box.x + 24f, box.y + 250f,
                box.width - 48f, 42f), feedback, 1.8f);
    }

    private bool DrawQuestionOption(Texture2D font, Rect row, string label, bool selected)
    {
        Event current = Event.current;
        bool hover = current != null && row.Contains(current.mousePosition);
        if (selected || hover)
            StardewUiAtlas.DrawTextureBox(row, StardewUiAtlas.Cursors,
                new Rect(375, 357, 3, 3), Color.white, 4f, false);
        DrawText(font, new Rect(row.x + 14f, row.y + 12f, row.width - 28f, 42f),
            label, 3f);
        if (!hover || current.type != EventType.MouseDown || current.button != 0)
            return false;
        current.Use();
        return true;
    }

    private void BuyBackpack()
    {
        int price = BackpackPrice;
        if (purchasePending || inventory == null || price == 0) return;
        OnlineGameState online = inventory.GetComponent<OnlineGameState>();
        if (online == null || online.Snapshot == null)
        {
            feedback = "Hãy đăng nhập và chờ cửa hàng tải xong.";
            return;
        }
        purchasePending = true;
        online.BuyBackpack(error =>
        {
            purchasePending = false;
            string message = string.IsNullOrEmpty(error)
                ? $"Ba lô của bạn giờ có {inventory.UnlockedSlots} ô!" : error;
            if (string.IsNullOrEmpty(error)) GameAudio.Play("purchase");
            FindFirstObjectByType<SeedShopController>()?.UpdateBackpackDisplay();
            Close();
            NpcConversation.ShowNotice(message);
        });
    }

    private void Buy(StockItem entry, ItemData item)
    {
        if (UsesServerStock(shopName) && serverStock == null)
        { feedback = "Hãy đăng nhập rồi mở lại cửa hàng."; return; }
        if (purchasePending || item == null || inventory == null)
        { feedback = "Món này không có sẵn."; return; }
        bool recipe = entry.ItemId.StartsWith("recipe_", StringComparison.Ordinal);
        bool rodUpgrade = IsRodUpgrade(entry.ItemId);
        bool recovery = shopName == MarlonRecoveryShop;
        if (!recipe && !rodUpgrade && !recovery && !inventory.CanAccept(item))
        { feedback = "Túi đồ đã đầy."; return; }
        OnlineGameState online = inventory.GetComponent<OnlineGameState>();
        if (online == null || online.Snapshot == null)
        { feedback = "Hãy đăng nhập và chờ cửa hàng tải xong."; return; }
        purchasePending = true;
        int version = openingVersion;
        feedback = "Đang mua...";
        online.Buy(entry.ItemId, 1, error =>
        {
            if (!IsOpen || openingVersion != version) return;
            purchasePending = false;
            feedback = string.IsNullOrEmpty(error)
                ? $"Đã mua {ShopDisplayName(entry.ItemId, item)}." : error;
            if (string.IsNullOrEmpty(error)) GameAudio.Play(recovery ? "newArtifact" : "purchase");
            if (error != null) return;
            if (recovery)
            {
                Close();
                NpcConversation.ShowNotice($"Marlon sẽ gửi {ShopDisplayName(entry.ItemId, item)} qua thư vào ngày mai.");
            }
            else if (recipe) LoadServerStock(version, "Đã học " + item.displayName + ".");
            else if (rodUpgrade) LoadServerStock(version, "Cần câu của bạn giờ là " + item.displayName + ".");
            else LoadServerStock(version, feedback);
        }, shopName, entry.Shelf);
    }

    private void OrderHouseUpgrade()
    {
        var online = inventory?.GetComponent<OnlineGameState>();
        if (online == null) return;
        purchasePending = true;
        int version = openingVersion;
        online.UpgradeHouse(error =>
        {
            if (!IsOpen || openingVersion != version) return;
            purchasePending = false;
            if (error != null) { feedback = error; return; }
            confirmHouseUpgrade = false;
            feedback = "Robin sẽ nâng cấp xong nhà sau 3 ngày.";
            GameAudio.Play("purchase");
        });
    }

    private static string ShopDisplayName(string id, ItemData item) => id switch
    {
        "seeds_parsnip" => "Parsnip Seeds",
        "seeds_potato" => "Potato Seeds",
        "seeds_cauliflower" => "Cauliflower Seeds",
        "seeds_green_bean" => "Bean Starter",
        "wood" => "Wood",
        "stone" => "Stone",
        "copper_ore" => "Copper Ore",
        "iron_ore" => "Iron Ore",
        "fishing_rod" => "Fishing Rod",
        "object_178" => "Cỏ khô",
        _ when id.StartsWith("recipe_", StringComparison.Ordinal) => item?.displayName ?? id,
        _ => !string.IsNullOrEmpty(item?.displayName) ? item.displayName : ItemNames.Get(id) ?? id.Replace('_', ' ')
    };

    private static bool IsLatinSpriteText(string value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        foreach (char character in value)
            if (character < 32 || character > 126) return false;
        return true;
    }

    private static Texture2D springObjectsTexture;
    private static Dictionary<string, string> furnitureDefinitions;
    private static readonly Dictionary<string, ItemData> merchantItems = new(StringComparer.Ordinal);
    private static Dictionary<string, GuildOffer> guildItems;

    /// <summary>Every shop's stock, prices and sale list come from the server (ShopMenu stocks, 1.5).</summary>
    private static bool UsesServerStock(string shop) => !string.IsNullOrEmpty(shop);

    private sealed class GuildStock
    {
        public GuildOffer[] Offers { get; set; }
    }

    private sealed class GuildOffer
    {
        public string ItemId { get; set; }
        public string Name { get; set; }
        public int Price { get; set; }
        public int Floor { get; set; }
        public int CombatLevel { get; set; }
        public int WeaponType { get; set; }
        public bool Slingshot { get; set; }
        public int MinDamage { get; set; }
        public int MaxDamage { get; set; }
        public int Speed { get; set; }
        public int Defense { get; set; }
        public float? CritChance { get; set; }
    }

    private static Dictionary<string, GuildOffer> GuildItems
    {
        get
        {
            if (guildItems != null) return guildItems;
            TextAsset source = Resources.Load<NpcCatalog>("NpcCatalog")?.adventureGuildStock;
            return guildItems = (source != null ? JsonConvert.DeserializeObject<GuildStock>(source.text)?.Offers : null)
                ?.ToDictionary(offer => offer.ItemId, StringComparer.Ordinal) ?? new();
        }
    }

    internal static ItemData ResolveMerchantItem(string id)
    {
        if (id == null) return null;
        if (id.StartsWith("tool_", StringComparison.Ordinal))
        {
            if (merchantItems.TryGetValue(id, out ItemData tool)) return tool;
            var animalTool = OnlineGameState.ResolveAnimalTool(id);
            if (animalTool != null) return merchantItems[id] = animalTool;
            return ResolveUpgradedTool(id);
        }
        if (merchantItems.TryGetValue(id, out ItemData cached)) return cached;
        var fishShopItem = ResolveFishShopItem(id);
        if (fishShopItem != null) return merchantItems[id] = fishShopItem;
        var counterItem = ResolveCounterItem(id) ?? ResolveShopRecipe(id);
        if (counterItem != null) return merchantItems[id] = counterItem;
        bool guildItem = GuildItems.TryGetValue(id, out GuildOffer offer);
        if (!guildItem && !id.StartsWith("furniture_", StringComparison.Ordinal)) return null;
        var catalog = Resources.Load<NpcCatalog>("NpcCatalog");
        if (catalog == null) return null;
        ItemData item;
        if (guildItem)
        {
            int tile = int.Parse(id.Substring(id.IndexOf('_') + 1));
            bool weaponItem = id.StartsWith("weapon_", StringComparison.Ordinal);
            if (!weaponItem && springObjectsTexture == null)
                springObjectsTexture = Resources.Load<Texture2D>("Maps/springobjects");
            var icon = ItemData.CreateAtlasSprite(weaponItem ? catalog.weaponsAtlas : springObjectsTexture, tile);
            if (icon == null) return null;
            if (weaponItem && !offer.Slingshot)
            {
                var weapon = MeleeWeaponData.Create(id, offer.Name, icon, (MeleeWeaponType)offer.WeaponType);
                // Data/Weapons already gave the weapon its stats; the listing's are only a fallback.
                if (!WeaponStats.Has(id) && offer.MinDamage > 0 && offer.MaxDamage >= offer.MinDamage)
                {
                    weapon.minDamage = offer.MinDamage;
                    weapon.maxDamage = offer.MaxDamage;
                    weapon.speed = offer.Speed;
                    weapon.addedDefense = offer.Defense;
                    weapon.critChance = offer.CritChance ?? weapon.critChance;
                }
                item = weapon;
            }
            else item = ScriptableObject.CreateInstance<ItemData>();
            item.displayName = offer.Name;
            item.icon = item.heldSprite = icon;
        }
        else
        {
            if (catalog.furnitureDefinitions == null || catalog.furnitureAtlas == null) return null;
            furnitureDefinitions ??= JsonConvert.DeserializeObject<Dictionary<string, string>>(catalog.furnitureDefinitions.text);
            string key = id.Substring("furniture_".Length);
            if (!int.TryParse(key, out int tile) || !furnitureDefinitions.TryGetValue(key, out string data)) return null;
            string[] fields = data.Split('/');
            var texture = catalog.furnitureAtlas;
            int columns = texture.width / 16;
            int width = 1, height = 2;
            string[] size = fields[2].Split(' ');
            if (size.Length == 2) { int.TryParse(size[0], out width); int.TryParse(size[1], out height); }
            if (width <= 0 || height <= 0)
                (width, height) = fields[1] switch
                {
                    "bench" or "couch" => (3, 2), "armchair" or "stool" or "dresser" => (2, 2),
                    "long table" => (5, 3), "bookcase" or "table" => (2, 3),
                    "rug" => (3, 2), "fireplace" => (2, 5), "lamp" => (1, 3), _ => (1, 2)
                };
            var source = new Rect(tile % columns * 16, texture.height - (tile / columns + height) * 16,
                width * 16, height * 16);
            if (source.yMin < 0 || source.xMax > texture.width) return null;
            item = ScriptableObject.CreateInstance<ItemData>();
            item.displayName = fields[0];
            item.icon = AtlasSprites.Get(texture, source, Vector2.one * 0.5f, 16f);
        }
        item.itemId = id;
        item.maxStackSize = id == "object_441" ? 999 : 1;
        merchantItems[id] = item;
        return item;
    }

    private static ItemData ResolveUpgradedTool(string id)
    {
        if (merchantItems.TryGetValue(id, out ItemData cached)) return cached;
        string code = id.Substring("tool_".Length);
        for (int tier = 0; tier < ToolUpgradeTiers.Length; tier++)
        {
            string prefix = ToolUpgradeTiers[tier];
            if (!code.StartsWith(prefix, StringComparison.Ordinal)) continue;
            string baseId = code.Substring(prefix.Length) switch
            {
                "Axe" => "axe", "Pickaxe" => "pickaxe", "Hoe" => "hoe", "WateringCan" => "watering_can", _ => null
            };
            if (baseId == null || FindItem(baseId) is not ToolData tool) return null;
            var upgraded = Instantiate(tool);
            upgraded.itemId = id;
            upgraded.displayName = prefix + " " + (baseId == "watering_can" ? "Watering Can" : code.Substring(prefix.Length));
            upgraded.upgradeLevel = tier + 1;
            int baseTile = tool.kind switch
            {
                PlayerItemKind.Hoe => 21, PlayerItemKind.Pickaxe => 105,
                PlayerItemKind.Axe => 189, _ => 273
            };
            int level = upgraded.upgradeLevel;
            int iconTile = baseTile + level * 7 + (level > 2 ? 21 : 0) +
                (tool.kind == PlayerItemKind.WateringCan ? 23 : 26);
            var toolsAtlas = Resources.Load<NpcCatalog>("NpcCatalog")?.toolsAtlas;
            upgraded.icon = ItemData.CreateAtlasSprite(toolsAtlas, iconTile) ?? tool.GetIcon();
            // Held and swung, it is the upgraded tool too, not the basic one it was copied from.
            upgraded.UseTierFrames(toolsAtlas, baseTile);
            merchantItems[id] = upgraded;
            return upgraded;
        }
        return null;
    }

    private static ItemData FindItem(string id)
    {
        var special = ResolveMerchantItem(id);
        if (special != null) return special;
        if (items == null)
        {
            items = new Dictionary<string, ItemData>(StringComparer.OrdinalIgnoreCase);
            foreach (ItemData item in Resources.LoadAll<ItemData>("OnlineItems"))
                if (item != null && !string.IsNullOrEmpty(item.itemId)) items[item.itemId] = item;
        }
        if (items.TryGetValue(id, out ItemData result)) return result;

        if (ItemCatalog.TryGetValue(id, out var info))
        {
            if (springObjectsTexture == null)
            {
                springObjectsTexture = Resources.Load<Texture2D>("Maps/springobjects");
#if UNITY_EDITOR
                if (springObjectsTexture == null)
                    springObjectsTexture = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Content/Maps/springobjects.png");
#endif
            }

            Sprite icon = null;
            if (springObjectsTexture != null && info.sheetIndex >= 0)
            {
                int cols = springObjectsTexture.width / 16;
                int col = info.sheetIndex % cols;
                int row = info.sheetIndex / cols;
                int y = springObjectsTexture.height - (row + 1) * 16;
                icon = AtlasSprites.Get(springObjectsTexture, new Rect(col * 16, y, 16, 16), new Vector2(0.5f, 0.5f), 16f);
            }

            var newItem = ScriptableObject.CreateInstance<ItemData>();
            newItem.itemId = id;
            newItem.displayName = info.name;
            newItem.description = info.name;
            newItem.icon = icon;
            newItem.maxStackSize = 999;
            newItem.kind = id.StartsWith("seeds_") ? PlayerItemKind.Seeds : PlayerItemKind.Material;

            items[id] = newItem;
            return newItem;
        }

        // Anything else the server sells (festival furniture, big craftables, hats) by its catalog id.
        return UnityEngine.Object.FindFirstObjectByType<OnlineGameState>()?.ResolveItem(id);
    }

    private static void DrawIcon(Rect destination, Sprite sprite)
    {
        Rect rect = sprite.textureRect;
        Texture2D texture = sprite.texture;
        float scale = Mathf.Min(destination.width / rect.width, destination.height / rect.height);
        Vector2 size = rect.size * scale;
        destination = new Rect(destination.center - size * 0.5f, size);
        GUI.DrawTextureWithTexCoords(destination, texture, new Rect(
            rect.x / texture.width, rect.y / texture.height,
            rect.width / texture.width, rect.height / texture.height));
    }

    private void Close()
    {
        if (farmTask != FarmTask.None) EndFarmTask();
        GameAudio.Play("bigDeSelect");
        InputController.SuppressWorldUseAfterModal();
        backpackQuestion = false;
        purchasePending = false;
        ResetBlacksmithMode(BlacksmithMode.Store);
        if (toolbarWasActive && toolbar != null) toolbar.gameObject.SetActive(true);
        toolbarWasActive = false;
        enabled = false;
    }

    private void OnDestroy()
    {
        if (farmTask != FarmTask.None) EndFarmTask();
        if (instance == this) instance = null;
        if (toolbarWasActive && toolbar != null) toolbar.gameObject.SetActive(true);
    }
}
