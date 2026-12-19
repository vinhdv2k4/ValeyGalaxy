using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>ShopMenu.draw (1.5): four rows of goods, the farmer's bag, the owner and the scroll bar, in its pixels.</summary>
public sealed partial class NpcShop
{
    // ShopMenu: width 1000 + borderWidth * 2, height 600 + borderWidth * 2.
    private const float CounterWidth = 1080f, CounterHeight = 680f, RowStep = 106f, RowHeight = 110f;
    private const float BagLeft = CounterWidth - 768f - 32f, BagTop = CounterHeight - 188f;
    private const float RunnerTop = 68f, RunnerHeight = 540f;
    private static readonly Color Wheat = new(245f / 255f, 222f / 255f, 179f / 255f);

    private struct CoinParticle { public Vector2 From, Velocity, Acceleration; public float Start, Scale; public int Coin; }
    private readonly List<CoinParticle> coins = new();
    private readonly List<(Vector2 From, float Start)> poofs = new();
    private static Dictionary<string, string> recipeIngredients;

    private static Rect UpArrow => new(CounterWidth + 16f, 16f, 44f, 48f);
    private static Rect DownArrow => new(CounterWidth + 16f, CounterHeight - 64f, 44f, 48f);
    private static Rect CloseButton => new(CounterWidth - 36f, -8f, 48f, 48f);
    private static Rect RowRect(int row) => new(16f, 16f + row * RowStep, CounterWidth - 32f, RowHeight);
    private static Rect SlotRect(int index) => new(BagLeft + index % 12 * 64f, BagTop + index / 12 * 68f, 64f, 64f);

    private void ScrollTo(int index) =>
        firstStockIndex = Mathf.Clamp(index, 0, Mathf.Max(0, (serverStock?.Length ?? 0) - 4));

    /// <summary>ShopMenu.setScrollBarToCurrentIndex.</summary>
    private float BarTop(int count) => firstStockIndex == count - 4 ? CounterHeight - 64f - 40f - 4f
        : RunnerTop + (int)RunnerHeight / Mathf.Max(1, count - 3) * firstStockIndex;

    private void DrawCounter()
    {
        if (StardewUiAtlas.Cursors == null) return;
        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.75f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = previous;

        float scale = Mathf.Min(1f, Screen.width / (CounterWidth + 128f), Screen.height / (CounterHeight + 32f));
        float viewWidth = Screen.width / scale, viewHeight = Screen.height / scale;
        // ShopMenu.updatePosition: the menu moves left of centre to make room for its owner.
        bool owner = HasOwner(shopName) && viewWidth * 0.5f - 440f - 320f > 0f &&
            PlayerPrefs.GetInt("GameMenu.ShowMerchantPortraits", 1) != 0;
        var origin = new Vector2(Mathf.Floor(viewWidth * 0.5f) - (owner ? 440f : 540f),
            Mathf.Floor(viewHeight * 0.5f) - CounterHeight * 0.5f);
        Matrix4x4 oldMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3(origin.x * scale, origin.y * scale, 0f), Quaternion.identity,
            new Vector3(scale, scale, 1f));
        try { DrawCounterPanel(owner, origin.x, new Vector2(viewWidth, viewHeight) - origin); }
        finally { GUI.matrix = oldMatrix; GUI.color = previous; }
    }

    private void DrawCounterPanel(bool owner, float roomLeft, Vector2 canvas)
    {
        Texture2D cursors = StardewUiAtlas.Cursors, font = StardewUiAtlas.FontBold;
        Event current = Event.current;
        Vector2 mouse = current.mousePosition;
        if (HandleCounterEvent(current, mouse, serverStock ?? Array.Empty<StockItem>())) return;
        StockItem[] stock = serverStock ?? Array.Empty<StockItem>();

        StardewUiAtlas.DrawTextureBox(new Rect(BagLeft - 24f, CounterHeight - 216f, 824f, 252f), cursors, ShopFrame, Color.white);
        StardewUiAtlas.DrawTextureBox(new Rect(0f, 0f, CounterWidth, CounterHeight - 220f), cursors, ShopFrame, Color.white);
        Vector2 shake = Time.unscaledTime < moneyShakeUntil
            ? new Vector2(UnityEngine.Random.Range(-3, 4), UnityEngine.Random.Range(-3, 4)) : Vector2.zero;
        // DayTimeMoneyBox.drawMoneyBox(x - 36, ...) draws the counter 28 pixels further right. The fair shows star tokens.
        StardewUiAtlas.DrawMoneyBox(new Vector2(-8f, CounterHeight - 220f) + shake, Funds);

        StockItem? row = null;
        for (int i = 0; i < 4 && firstStockIndex + i < stock.Length; i++)
        {
            bool hovered = !draggingBar && RowRect(i).Contains(mouse);
            // Two rows share four pixels: a click there goes to the first.
            if (hovered && row == null) row = stock[firstStockIndex + i];
            DrawRow(RowRect(i), stock[firstStockIndex + i], hovered, cursors, font);
        }
        if (serverStock != null && stock.Length == 0)
            GameText.Draw(new Rect(0f, CounterHeight * 0.5f - 128f, CounterWidth, 48f), "Hết hàng", GameText.Face.Dialogue,
                centered: true, shadow: false);

        int slot = DrawBag(mouse);
        DrawParticles();
        StardewUiAtlas.DrawCursorsSprite(UpArrow, ScrollUp);
        StardewUiAtlas.DrawCursorsSprite(DownArrow, ScrollDown);
        if (stock.Length > 4)
        {
            StardewUiAtlas.DrawTextureBox(new Rect(CounterWidth + 28f, RunnerTop, 24f, RunnerHeight), cursors,
                new Rect(403, 383, 6, 6), Color.white);
            StardewUiAtlas.DrawCursorsSprite(new Rect(CounterWidth + 28f, BarTop(stock.Length), 24f, 40f), new Rect(435, 463, 6, 10));
        }
        StardewUiAtlas.DrawCursorsSprite(CloseButton, StardewUiAtlas.UpperRightCloseButtonRect);
        if (!string.IsNullOrEmpty(feedback))
        {
            float height = GameText.MeasureHeight(feedback, 208f, GameText.Face.Small) + 36f;
            StardewUiAtlas.DrawTextureBox(new Rect(-8f, CounterHeight - 144f, 248f, height), cursors, ShopFrame, Color.white, 4f, false);
            GameText.Draw(new Rect(12f, CounterHeight - 126f, 212f, height), feedback, GameText.Face.Small);
        }
        if (owner) DrawOwner(roomLeft);
        if (current.type == EventType.Repaint) { hoveredRow = row; hoveredSlot = slot; }

        if (row is StockItem shown) { DrawRowTooltip(shown, canvas); return; }
        // performHoverAction: what the shop buys shows its name, count and the price of the whole stack.
        if (slot < 0 || inventory.GetSlot(slot) is not InventorySlot held) return;
        int value = SaleValue(held.itemData?.itemId);
        if (value > 0)
            GameText.DrawTooltip(null, $"{ShopDisplayName(held.itemData.itemId, held.itemData)} x{held.amount}",
                canvas.x, canvas.y, null, null, value * held.amount);
    }

    /// <summary>The menu's mouse: wheel, scroll bar, arrows, rows, bag; true when the menu closed.</summary>
    private bool HandleCounterEvent(Event current, Vector2 mouse, StockItem[] stock)
    {
        int last = Mathf.Max(0, stock.Length - 4);
        if (current.type == EventType.ScrollWheel)
        {
            int target = Mathf.Clamp(firstStockIndex + (current.delta.y > 0f ? 1 : -1), 0, last);
            if (target != firstStockIndex) { firstStockIndex = target; GameAudio.Play("shiny4"); }
            current.Use();
            return false;
        }
        if (current.rawType == EventType.MouseUp && current.button == 0) draggingBar = false;
        if (draggingBar && current.type == EventType.MouseDrag) { DragBar(mouse.y, stock.Length); current.Use(); return false; }
        if (current.type != EventType.MouseDown || current.button > 1) return false;
        bool right = current.button == 1;
        current.Use();
        if (!right)
        {
            if (CloseButton.Contains(mouse)) { Close(); return true; }
            if (DownArrow.Contains(mouse))
            {
                if (firstStockIndex < last) { firstStockIndex++; GameAudio.Play("shwip"); }
                return false;
            }
            if (UpArrow.Contains(mouse) && firstStockIndex > 0) { firstStockIndex--; GameAudio.Play("shwip"); return false; }
            if (stock.Length > 4 && mouse.x > CounterWidth && mouse.x < CounterWidth + 128f && mouse.y > 0f && mouse.y < CounterHeight)
            {
                // The bar is dragged; a click beside it jumps there once.
                if (new Rect(CounterWidth + 28f, BarTop(stock.Length), 24f, 40f).Contains(mouse)) draggingBar = true;
                else DragBar(mouse.y, stock.Length);
                return false;
            }
        }
        int slots = inventory != null ? inventory.UnlockedSlots : 0;
        for (int slot = 0; slot < slots; slot++)
            if (SlotRect(slot).Contains(mouse))
            {
                if (!SellClick(slot, right)) holdRefused = true;
                return false;
            }
        for (int i = 0; i < 4 && firstStockIndex + i < stock.Length; i++)
            if (RowRect(i).Contains(mouse))
            {
                if (!BuyClick(stock[firstStockIndex + i], right)) holdRefused = true;
                return false;
            }
        if (right || mouse.x >= -64f && mouse.y >= -64f && mouse.x <= CounterWidth + 128f && mouse.y <= CounterHeight + 64f)
            return false;
        Close();
        return true;
    }

    /// <summary>ShopMenu.leftClickHeld.</summary>
    private void DragBar(float y, int count)
    {
        float before = BarTop(count);
        ScrollTo((int)(count * ((y - RunnerTop) / RunnerHeight)));
        if (!Mathf.Approximately(before, BarTop(count))) GameAudio.Play("shiny4");
    }

    private void DrawRow(Rect bounds, StockItem entry, bool hovered, Texture2D cursors, Texture2D font)
    {
        StardewUiAtlas.DrawTextureBox(bounds, cursors, StockRow, hovered ? Wheat : Color.white, 4f, false);
        ItemData item = FindItem(entry.ItemId);
        StardewUiAtlas.DrawCursorsSprite(new Rect(bounds.x + 20f, bounds.y + 20f, 72f, 72f), new Rect(296, 363, 18, 18));
        var icon = new Rect(bounds.x + 24f, bounds.y + 24f, 64f, 64f);
        if (item != null && item.GetIcon() != null) DrawIcon(icon, item.GetIcon());
        ItemQuality.DrawStar(icon, entry.ItemId);
        if (entry.Stock >= 0) DrawStockCount(icon, Mathf.Max(1, entry.Stock - PendingOf(entry)));
        // Cursors2 (64, 240): the mark over goods that can be bought back.
        Texture2D cursors2 = entry.BuyBack && FarmRanchAssets.Instance != null ? FarmRanchAssets.Instance.cursors2 : null;
        if (cursors2 != null) DrawCell(cursors2, new Rect(icon.x - 32f, icon.y - 32f, 64f, 64f), new Rect(64, 240, 16, 16));
        DrawText(font, new Rect(bounds.x + 104f, bounds.y + 28f, 640f, 55f), RowName(entry, item), 3f);

        Color color = GUI.color;
        if (entry.Price > 0)
        {
            string price = entry.Price.ToString();
            if (Funds < entry.Price) GUI.color = new Color(color.r, color.g, color.b, color.a * 0.5f);
            float width = NpcBitmapText.GetStringWidth(price + " ", 3f);
            DrawText(font, new Rect(bounds.xMax - width - 60f, bounds.y + 28f, width + 24f, 55f), price, 3f);
            GUI.color = color;
            // ShopMenu currency 1: star tokens at the fair; gold everywhere else.
            StardewUiAtlas.DrawCursorsSprite(new Rect(bounds.xMax - 52f, bounds.y + 36f, 36f, 40f),
                IsStarTokenShop ? StarTokenIcon : GoldIcon);
        }
        else if (entry.TradeItem != null)
        {
            bool enough = CountInBag(entry.TradeItem) - PendingTrade(entry.TradeItem) >= entry.TradeAmount;
            string amount = "x" + entry.TradeAmount;
            float width = NpcBitmapText.GetStringWidth(amount, 3f);
            ItemData trade = FindItem(entry.TradeItem);
            GUI.color = new Color(color.r, color.g, color.b, color.a * (enough ? 1f : 0.25f));
            if (trade != null && trade.GetIcon() != null)
                DrawIcon(new Rect(bounds.xMax - 88f - width, bounds.y + 24f, 64f, 64f), trade.GetIcon());
            GUI.color = new Color(color.r, color.g, color.b, color.a * (enough ? 1f : 0.5f));
            DrawText(font, new Rect(bounds.xMax - width - 16f, bounds.y + 44f, width + 24f, 55f), amount, 3f);
            GUI.color = color;
        }
    }

    /// <summary>StackDrawType.Draw_OneInclusive: a limited row shows its count even when one is left.</summary>
    private static void DrawStockCount(Rect icon, int amount)
    {
        if (amount != 1) { StardewUiAtlas.DrawStackCount(icon, amount); return; }
        Rect digit = StardewUiAtlas.StackDigitBounds(icon, 1, 0);
        StardewUiAtlas.DrawCursorsSprite(new Rect(digit.position + StardewUiAtlas.StackShadowOffset, digit.size),
            StardewUiAtlas.TinyDigitSource('1'), StardewUiAtlas.StackShadowColor);
        StardewUiAtlas.DrawCursorsSprite(digit, StardewUiAtlas.TinyDigitSource('1'));
    }

    /// <summary>The desert trader gives hay three at a time, and the row says so.</summary>
    private string RowName(StockItem entry, ItemData item) => ShopDisplayName(entry.ItemId, item) +
        (shopName == DesertTraderShopName && entry.ItemId == "object_178" ? " x3" : "");

    private void DrawRowTooltip(StockItem entry, Vector2 canvas)
    {
        ItemData item = FindItem(entry.ItemId);
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(item?.description)) lines.Add(item.description);
        if (entry.ItemId.StartsWith("recipe_", StringComparison.Ordinal) && Ingredients(entry.ItemId[7..]) is string needs) lines.Add(needs);
        if (entry.TradeItem != null)
            lines.Add($"Đổi: {entry.TradeAmount} {ShopDisplayName(entry.TradeItem, FindItem(entry.TradeItem))} (có {CountInBag(entry.TradeItem)})");
        // The hover box's price has the gold coin: star tokens are written out.
        if (IsStarTokenShop && entry.Price > 0) lines.Add($"Giá: {entry.Price:N0} sao");
        GameText.DrawTooltip(RowName(entry, item), lines.Count == 0 ? null : string.Join("\n", lines), canvas.x, canvas.y,
            GameText.ItemRows(item), item, entry.Price > 0 && !IsStarTokenShop ? entry.Price : -1);
    }

    /// <summary>CraftingRecipe.drawRecipeDescription: what a recipe on sale needs.</summary>
    private string Ingredients(string productId)
    {
        if (recipeIngredients == null)
        {
            if (funds == null) return null;
            recipeIngredients = new Dictionary<string, string>(StringComparer.Ordinal);
            ReadIngredients(funds.CookingRecipes, cooking: true);
            ReadIngredients(funds.CraftingRecipes, cooking: false);
        }
        return recipeIngredients.GetValueOrDefault(productId);
    }

    private static void ReadIngredients(TextAsset source, bool cooking)
    {
        var recipes = source == null ? null : JsonConvert.DeserializeObject<Dictionary<string, string>>(source.text);
        if (recipes == null) return;
        foreach (string data in recipes.Values)
        {
            string[] fields = data.Split('/');
            if (fields.Length < 4) continue;
            string product = (!cooking && fields[3] == "true" ? "big_craftable_" : "object_") + fields[2].Split(' ')[0];
            string[] tokens = fields[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var text = new System.Text.StringBuilder("Nguyên liệu:");
            for (int i = 0; i + 1 < tokens.Length; i += 2)
                text.Append("\n- ").Append(tokens[i + 1]).Append(' ').Append(RecipeCategories.IsCategory(tokens[i])
                    ? RecipeCategories.Label(tokens[i])
                    : ItemNames.Get("object_" + tokens[i]) ?? FarmRanchAssets.ItemName("object_" + tokens[i]) ?? tokens[i]);
            recipeIngredients.TryAdd(product, text.ToString());
        }
    }

    /// <summary>InventoryMenu.draw: what this shop does not buy is shown at a quarter of its strength.</summary>
    private int DrawBag(Vector2 mouse)
    {
        int hovered = -1;
        if (inventory == null) return hovered;
        for (int index = 0; index < PlayerInventory.MaxCapacity; index++)
        {
            Rect rect = SlotRect(index);
            StardewUiAtlas.DrawMenuTilesSprite(rect, StardewUiAtlas.SlotNormalRect);
            if (index >= inventory.UnlockedSlots)
            {
                StardewUiAtlas.DrawMenuTilesSprite(rect, StardewUiAtlas.SlotLockedRect, new Color(1f, 1f, 1f, 0.5f));
                continue;
            }
            if (inventory.GetSlot(index) is not InventorySlot item || item.IsEmpty) continue;
            int amount = item.amount - PendingSale(index);
            if (amount <= 0) continue;
            if (!draggingBar && rect.Contains(mouse)) hovered = index;
            Sprite icon = item.inventoryIcon != null ? item.inventoryIcon : item.itemData?.GetIcon();
            Color color = GUI.color;
            if (SaleValue(item.itemData?.itemId) == 0) GUI.color = new Color(color.r, color.g, color.b, color.a * 0.25f);
            if (icon != null) DrawIcon(rect, icon);
            GUI.color = color;
            StardewUiAtlas.DrawStackCount(rect, amount, item.itemData?.itemId);
        }
        return hovered;
    }

    /// <summary>The owner's portrait 320 pixels left of the menu and the line in a hover box under it.</summary>
    private void DrawOwner(float roomLeft)
    {
        if (ownerPortrait != null)
        {
            StardewUiAtlas.DrawCursorsSprite(new Rect(-320f, 0f, 296f, 296f), PortraitFrame);
            DrawIcon(new Rect(-300f, 20f, 256f, 256f), ownerPortrait);
        }
        if (string.IsNullOrEmpty(ownerLine)) return;
        float width = GameText.Wrap(ownerLine, 304f, GameText.Face.Dialogue).Max(line => GameText.Measure(line, GameText.Face.Dialogue));
        float x = -width - 64f;
        if (roomLeft + x <= 0f) return;
        float height = GameText.MeasureHeight(ownerLine, 304f, GameText.Face.Dialogue);
        var box = new Rect(x, ownerPortrait != null ? 312f : 0f, width + 32f, height + 36f);
        StardewUiAtlas.DrawTextureBox(box, StardewUiAtlas.MenuTiles, StardewUiAtlas.MenuBoxSourceRect, Color.white, 1f);
        GameText.Draw(new Rect(box.x + 16f, box.y + 18f, 304f, height), ownerLine, GameText.Face.Dialogue);
    }

    // ---- Coins ----------------------------------------------------------------------------------

    /// <summary>Two showers of coins (TileSheets/debris): small ones falling, big ones flying to the money box.</summary>
    private void SpawnCoins(Vector2 slot, int count)
    {
        Vector2 from = slot + new Vector2(32f, 32f);
        Vector2 toMoney = (new Vector2(-36f, CounterHeight - 224f) - from).normalized;
        for (int i = 0; i < count; i++)
        {
            coins.Add(new CoinParticle
            {
                From = from, Velocity = new Vector2(UnityEngine.Random.Range(-3, 4), -4f), Acceleration = new Vector2(0f, 0.5f),
                Start = Time.unscaledTime + i * 0.025f, Scale = 2f, Coin = UnityEngine.Random.Range(0, 2)
            });
            coins.Add(new CoinParticle
            {
                From = from, Velocity = toMoney * 8f, Acceleration = toMoney * 0.5f,
                Start = Time.unscaledTime + i * 0.05f, Scale = 4f, Coin = UnityEngine.Random.Range(0, 2)
            });
        }
    }

    private void DrawParticles()
    {
        if (Event.current.type != EventType.Repaint || coins.Count == 0 && poofs.Count == 0) return;
        var catalog = Resources.Load<NpcCatalog>("NpcCatalog");
        if (catalog == null) return;
        Color color = GUI.color;
        // Motion, acceleration and a 0.025 fade at every sixtieth of a second.
        coins.RemoveAll(coin => (Time.unscaledTime - coin.Start) * 60f >= 40f);
        foreach (CoinParticle coin in coins)
        {
            float ticks = (Time.unscaledTime - coin.Start) * 60f;
            if (ticks < 0f || catalog.debrisAtlas == null) continue;
            Vector2 at = coin.From + coin.Velocity * ticks + coin.Acceleration * (ticks * ticks * 0.5f);
            GUI.color = new Color(color.r, color.g, color.b, color.a * (1f - ticks * 0.025f));
            DrawCell(catalog.debrisAtlas, new Rect(at.x, at.y, 16f * coin.Scale, 16f * coin.Scale), new Rect(coin.Coin * 16, 64, 16, 16));
        }
        GUI.color = color;
        // TemporaryAnimatedSprite(5, ...): row 5 of TileSheets/animations, eight frames of 100 ms, rising slowly.
        poofs.RemoveAll(poof => Time.unscaledTime - poof.Start >= 0.8f);
        if (catalog.animationsAtlas == null) return;
        foreach (var (from, start) in poofs)
        {
            float age = Time.unscaledTime - start;
            DrawCell(catalog.animationsAtlas, new Rect(from.x, from.y - age * 30f, 64f, 64f), new Rect((int)(age / 0.1f) * 64, 320, 64, 64));
        }
    }

    /// <summary>A cell of a sheet, given from its top-left corner.</summary>
    private static void DrawCell(Texture2D sheet, Rect destination, Rect source) =>
        GUI.DrawTextureWithTexCoords(destination, sheet, StardewUiAtlas.ToUv(source, sheet.width, sheet.height));
}
