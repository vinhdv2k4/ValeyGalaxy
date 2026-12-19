using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>Shop menu requests (ShopMenu): one visit's stock, buying, buying back, selling, and Gil's rewards.</summary>
public sealed partial class StartupApiClient
{
    /// <summary>One shop row; a buy-back row was sold since the menu opened.</summary>
    [Serializable] internal sealed class CounterOffer
    {
        public string itemId; public int price; public int stock = -1;
        public string tradeItem; public int tradeAmount; public bool shelf, buyBack;
    }
    [Serializable] internal sealed class CounterStock { public CounterOffer[] offers; public ShopSale[] buys; public string closed; }

    internal IEnumerator LoadCounter(string shop, string visit, Action<CounterStock, string> done) =>
        Send("GET", "/api/game/shop/" + shop + "?visit=" + UnityWebRequest.EscapeURL(visit), null, (json, error) =>
            done(error == null ? JsonUtility.FromJson<CounterStock>(json) : null, error));

    internal IEnumerator BuyAtCounter(string shop, string visit, string itemId, int amount, bool fromShelf, bool buyBack,
        Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/buy", new CounterBuyBody
        {
            requestId = Guid.NewGuid().ToString(), itemId = itemId, amount = amount, shop = shop,
            fromShelf = fromShelf, visit = visit, buyBack = buyBack
        }, done);

    /// <param name="single">A right click (one item, or half the stack with Shift) instead of the whole stack.</param>
    internal IEnumerator SellAtCounter(string shop, string visit, int slot, string itemId, int amount, bool single,
        Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/sell", new CounterSellBody
        {
            requestId = Guid.NewGuid().ToString(), slot = slot, itemId = itemId, amount = amount, shop = shop,
            visit = visit, single = single
        }, done);

    internal IEnumerator TakeGilRewards(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/guild/gil", new RequestBody { requestId = Guid.NewGuid().ToString() }, done);

    [Serializable] private sealed class CounterBuyBody
    { public string requestId, itemId, shop, visit; public int amount; public bool fromShelf, buyBack; }
    [Serializable] private sealed class CounterSellBody
    { public string requestId, itemId, shop, visit; public int slot, amount; public bool single; }
}
