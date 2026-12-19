using System;
using System.Collections;

/// <summary>The shop menu's requests (NpcShop.Counter) and Gil's rewards, sent from where the farmer stands.</summary>
public sealed partial class OnlineGameState
{
    internal void LoadCounter(string shop, string visit, Action<StartupApiClient.CounterStock, string> done)
    {
        if (api == null || Snapshot == null) { done(null, "Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.LoadCounter(shop, visit, done));
    }

    internal void BuyAtCounter(string shop, string visit, string itemId, int amount, bool fromShelf, bool buyBack,
        Action<string> done) =>
        SendFromCounter(api?.BuyAtCounter(shop, visit, itemId, amount, fromShelf, buyBack,
            (snapshot, error) => { ApplyResult(snapshot, error); done(error); }), done);

    internal void SellAtCounter(string shop, string visit, int slot, string itemId, int amount, bool single,
        Action<string> done) =>
        SendFromCounter(api?.SellAtCounter(shop, visit, slot, itemId, amount, single,
            (snapshot, error) => { ApplyResult(snapshot, error); done(error); }), done);

    internal void TakeGilRewards(Action<string> done) =>
        SendFromCounter(api?.TakeGilRewards((snapshot, error) => { ApplyResult(snapshot, error); done(error); }), done);

    private void SendFromCounter(IEnumerator request, Action<string> done)
    {
        if (request == null || Snapshot == null) { done("Bạn chưa đăng nhập."); return; }
        StartCoroutine(AtCurrentSpot(request));
    }
}
