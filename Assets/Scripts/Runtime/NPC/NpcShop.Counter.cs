using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The shop menu's clicks and requests (ShopMenu, 1.5): buying 1/5/25 at a time, holding the right button to keep
/// buying or selling, and the buy-back rows. Every price, stock and daily limit is the server's; this only asks.
/// Bought goods go straight to the bag (the original puts them on the cursor). Drawn by NpcShop.CounterView.
/// </summary>
public sealed partial class NpcShop
{
    // Game1.updateActiveMenu: a held right button clicks again after 650 ms, then every 50 ms.
    private const float HoldDelay = 0.65f, HoldInterval = 0.05f;

    /// <summary>Clicks for the server: one order is being answered while the next gathers the held clicks.</summary>
    private sealed class Order
    {
        public bool Sell, Single, Eaten, Recovery;
        public StockItem Entry;
        public int Slot, Amount, UnitPrice;
        public string ItemId;
        public long Money => (long)UnitPrice * Amount;
    }

    private Order sending, waiting;
    private string visit, ownerLine;
    private Sprite ownerPortrait;
    private int loadSequence, openedOnFrame;
    private StockItem? hoveredRow;
    private int hoveredSlot = -1;
    private float heldFor;
    private bool holdRefused, draggingBar;

    private void ResetCounter()
    {
        sending = waiting = null;
        visit = Guid.NewGuid().ToString("N");
        ownerLine = null;
        ownerPortrait = HasOwner(shopName) ? OwnerPortrait(shopName) : null;
        loadSequence++;
        hoveredRow = null;
        hoveredSlot = -1;
        heldFor = 0f;
        holdRefused = draggingBar = false;
        openedOnFrame = Time.frameCount;
        coins.Clear();
        poofs.Clear();
    }

    /// <summary>Closing the menu: held clicks that were not sent yet still count.</summary>
    private void FinishCounter()
    {
        var online = waiting == null || inventory == null ? null : inventory.GetComponent<OnlineGameState>();
        if (online != null) online.StartCoroutine(SendWhenFree(online, shopName, visit, waiting, sending));
        waiting = null;
    }

    private System.Collections.IEnumerator SendWhenFree(OnlineGameState online, string shop, string visitId, Order order, Order before)
    {
        while (before != null && sending == before) yield return null;
        Send(online, shop, visitId, order, error => { if (error != null) HudToast.ShowError(error); });
    }

    private void LoadServerStock(int version)
    {
        var online = inventory?.GetComponent<OnlineGameState>();
        if (online == null) { feedback = "Hãy đăng nhập để mua đồ."; return; }
        int sequence = ++loadSequence;
        online.LoadCounter(shopName, visit, (response, error) =>
        {
            if (!IsOpen || openingVersion != version || sequence != loadSequence) return;
            if (!string.IsNullOrEmpty(response?.closed))
            {
                Close();
                NpcConversation.ShowNotice(response.closed);
                return;
            }
            if (response?.offers == null) { feedback = error ?? "Không tải được cửa hàng."; return; }
            bool first = serverStock == null;
            serverStock = response.offers.Select(offer => new StockItem(offer.itemId, offer.price, offer.stock,
                offer.tradeItem, offer.tradeAmount, offer.shelf, offer.buyBack)).ToArray();
            shopBuys = response.buys?.Where(sale => sale != null && sale.price > 0)
                .GroupBy(sale => sale.itemId).ToDictionary(group => group.Key, group => group.First().price);
            ScrollTo(firstStockIndex);
            if (!first) return;
            feedback = "";
            ownerLine = HasOwner(shopName) ? NpcNames.Localize(OwnerLine(shopName, serverStock)) : null;
        });
    }

    // ---- Clicks ---------------------------------------------------------------------------------

    private void UpdateCounter()
    {
        var keyboard = Keyboard.current;
        if (Time.frameCount != openedOnFrame && (keyboard != null &&
                (keyboard.escapeKey.wasPressedThisFrame || GameKeys.Pressed(GameKey.Interact)) ||
                Gamepad.current?.buttonEast.wasPressedThisFrame == true))
        {
            Close();
            return;
        }
        if (Mouse.current == null || !Mouse.current.rightButton.isPressed)
        {
            heldFor = 0f;
            holdRefused = false;
            return;
        }
        heldFor += Time.unscaledDeltaTime;
        if (holdRefused || heldFor < HoldDelay) return;
        heldFor = HoldDelay - HoldInterval;
        if (hoveredRow is StockItem row) holdRefused = !BuyClick(row, right: true, held: true);
        else if (hoveredSlot >= 0) holdRefused = !SellClick(hoveredSlot, right: true, held: true);
    }

    /// <summary>How many Shift (5) and Shift with Ctrl (25) ask for; 0 without Shift.</summary>
    private static int ShiftAmount()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null || !keyboard.leftShiftKey.isPressed) return 0;
        return keyboard.leftCtrlKey.isPressed ? 25 : 5;
    }

    /// <summary>receiveLeftClick / receiveRightClick on a row; false when holding on buys nothing more.</summary>
    private bool BuyClick(StockItem entry, bool right, bool held = false)
    {
        ItemData item = FindItem(entry.ItemId);
        if (item == null || inventory == null) { feedback = "Món này không có sẵn."; return false; }
        bool recipe = entry.ItemId.StartsWith("recipe_", StringComparison.Ordinal);
        bool recovery = shopName == MarlonRecoveryShop;
        // Krobus's and the fair's Stardrop are eaten on the spot (Object.actionWhenPurchased).
        bool eaten = entry.ItemId == "object_434" && !entry.BuyBack && (shopName == "Krobus" || IsStarTokenShop);
        bool once = recipe || recovery || eaten || IsRodUpgrade(entry.ItemId);
        if (once && (sending != null || waiting != null)) return false;

        int stock = entry.Stock < 0 ? int.MaxValue : entry.Stock - PendingOf(entry);
        if (stock <= 0) return false;
        long money = Funds;
        int amount = 1, many = once ? 0 : ShiftAmount();
        if (many > 0 && (!right || entry.Price > 0))
            amount = (int)Math.Min(Math.Min(many, money / Math.Max(1, entry.Price)), stock);
        amount = Math.Min(amount, Mathf.Max(1, item.maxStackSize));
        if (amount <= 0)
        {
            if (!right) Refuse(entry.Price > 0);
            return false;
        }
        if ((long)entry.Price * amount > money ||
            entry.TradeItem != null && CountInBag(entry.TradeItem) - PendingTrade(entry.TradeItem) < entry.TradeAmount * amount)
        {
            Refuse(entry.Price > 0);
            return false;
        }
        if (!once && !inventory.CanAccept(item))
        {
            feedback = "Túi đồ đã đầy.";
            GameAudio.Play("cancel");
            return false;
        }
        if (!Queue(new Order
            {
                Entry = entry, ItemId = entry.ItemId, Amount = amount, UnitPrice = entry.Price, Slot = -1,
                Eaten = eaten, Recovery = recovery
            })) return true;
        feedback = "";
        // ShopMenu.purchaseSound and purchaseRepeatSound; a recipe is learnt with its own.
        GameAudio.Play(recipe ? "newRecipe" : held ? "purchaseRepeat" : "purchaseClick");
        return !once;
    }

    /// <summary>The left button sells the whole stack, the right one a single item (half the stack with Shift).</summary>
    private bool SellClick(int slot, bool right, bool held = false)
    {
        if (inventory == null || inventory.GetSlot(slot) is not InventorySlot item || item.IsEmpty) return false;
        string itemId = item.itemData?.itemId;
        int left = item.amount - PendingSale(slot), price = right ? SaleValue(itemId) : StackValue(slot, itemId);
        if (price <= 0 || left <= 0) return false;
        int amount = !right ? left : ShiftAmount() > 0 ? (left + 1) / 2 : 1;
        if (!Queue(new Order { Sell = true, Single = right, Slot = slot, ItemId = itemId, Amount = amount, UnitPrice = price }))
            return true;
        feedback = "";
        bool emptied = amount == left;
        if (right)
        {
            GameAudio.Play(held ? "purchaseRepeat" : "purchaseClick");
            if (emptied) GameAudio.Play("sell");
        }
        else
        {
            GameAudio.Play("sell");
            GameAudio.Play("purchase");
        }
        SpawnCoins(SlotRect(slot).position, right ? 2 : amount / 8 + 2);
        if (emptied) poofs.Add((SlotRect(slot).center, Time.unscaledTime));
        return !emptied;
    }

    private void Refuse(bool shakeMoney)
    {
        if (shakeMoney) MoneyDial.Shake();
        GameAudio.Play("cancel");
    }

    /// <summary>What each piece brings when the slot's whole stack is sold: a large stack lowers its own price.</summary>
    private int StackValue(int slot, string itemId)
    {
        int single = SaleValue(itemId);
        var market = single > 0 ? BagPriceOf(slot) : null;
        return market is { seasonPercent: > 0, stackPrice: > 0 } ? Mathf.Min(single, market.stackPrice) : single;
    }

    private OnlineBagPrice BagPriceOf(int slot) =>
        MarketPrices.Of(inventory != null ? inventory.GetComponent<OnlineGameState>()?.Snapshot : null, slot);

    private int SaleValue(string itemId) =>
        itemId != null && shopBuys != null && SellsToShop(shopName) ? shopBuys.GetValueOrDefault(itemId) : 0;

    // ---- Requests -------------------------------------------------------------------------------

    private static bool SameRow(StockItem a, StockItem b) => a.ItemId == b.ItemId && a.Price == b.Price &&
        a.Shelf == b.Shelf && a.BuyBack == b.BuyBack && a.TradeItem == b.TradeItem;

    private IEnumerable<Order> Pending()
    {
        if (sending != null) yield return sending;
        if (waiting != null) yield return waiting;
    }

    private int PendingOf(StockItem entry) => Pending().Where(o => !o.Sell && SameRow(o.Entry, entry)).Sum(o => o.Amount);
    private int PendingSale(int slot) => Pending().Where(o => o.Sell && o.Slot == slot).Sum(o => o.Amount);
    private int PendingTrade(string itemId) =>
        Pending().Where(o => !o.Sell && o.Entry.TradeItem == itemId).Sum(o => o.Amount * o.Entry.TradeAmount);

    /// <summary>The money shown and spent from: the server's, with the clicks it has not answered yet.</summary>
    private long Funds => (IsStarTokenShop ? StarTokens : inventory?.GetComponent<OnlineGameState>()?.Snapshot?.money ?? 0) +
        Pending().Sum(order => order.Sell ? order.Money : -order.Money);

    /// <summary>Sends the order, or keeps it (joined with equal clicks) until the one before is answered.</summary>
    private bool Queue(Order order)
    {
        if (sending == null) return Dispatch(order);
        if (waiting == null) { waiting = order; return true; }
        if (waiting.Sell != order.Sell || waiting.Single != order.Single || waiting.Slot != order.Slot ||
            waiting.ItemId != order.ItemId || !order.Sell && (!SameRow(waiting.Entry, order.Entry) ||
                waiting.Amount + order.Amount > Mathf.Max(1, FindItem(order.ItemId)?.maxStackSize ?? 1))) return false;
        waiting.Amount += order.Amount;
        return true;
    }

    private static void Send(OnlineGameState online, string shop, string visitId, Order order, Action<string> done)
    {
        if (order.Sell) online.SellAtCounter(shop, visitId, order.Slot, order.ItemId, order.Amount, order.Single, done);
        else online.BuyAtCounter(shop, visitId, order.ItemId, order.Amount, order.Entry.Shelf, order.Entry.BuyBack, done);
    }

    private bool Dispatch(Order order)
    {
        var online = inventory?.GetComponent<OnlineGameState>();
        if (online == null || online.Snapshot == null) { feedback = "Hãy đăng nhập và chờ cửa hàng tải xong."; return false; }
        sending = order;
        int version = openingVersion;
        Send(online, shopName, visit, order, error =>
        {
            if (sending == order) sending = null;
            bool open = IsOpen && openingVersion == version;
            if (error == null && (order.Eaten || order.Recovery)) { Bought(order, online, open); return; }
            if (!open) { if (error != null) HudToast.ShowError(error); return; }
            if (error != null)
            {
                waiting = null;
                holdRefused = true;
                feedback = error;
                GameAudio.Play("cancel");
                LoadServerStock(version);
                return;
            }
            if (!order.Sell) TakeFromRow(order);
            if (waiting != null)
            {
                Order next = waiting;
                waiting = null;
                Dispatch(next);
            }
            else LoadServerStock(version);
        });
        return true;
    }

    /// <summary>The two purchases that close the menu: an eaten Stardrop and Marlon's recovered stack.</summary>
    private void Bought(Order order, OnlineGameState online, bool open)
    {
        if (open) Close();
        if (order.Eaten)
            online.GetComponent<NetworkPlayerController>()?.PresentStardrop(FindItem(order.ItemId)?.GetIcon());
        else
            NpcConversation.ShowNotice($"Marlon sẽ gửi {ShopDisplayName(order.ItemId, FindItem(order.ItemId))} qua thư vào ngày mai.");
    }

    /// <summary>The row's own count goes down at once; the reload that follows brings the server's.</summary>
    private void TakeFromRow(Order order)
    {
        if (serverStock == null) return;
        int index = Array.FindIndex(serverStock, row => SameRow(row, order.Entry));
        if (index < 0 || serverStock[index].Stock < 0) return;
        StockItem old = serverStock[index];
        int left = old.Stock - order.Amount;
        if (left > 0)
            serverStock[index] = new StockItem(old.ItemId, old.Price, left, old.TradeItem, old.TradeAmount, old.Shelf, old.BuyBack);
        else serverStock = serverStock.Where((_, i) => i != index).ToArray();
        ScrollTo(firstStockIndex);
    }
}
