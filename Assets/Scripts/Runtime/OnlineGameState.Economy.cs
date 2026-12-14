using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Money requests: shops, shipping, Joja, crafting and Clint's upgrades.</summary>
public sealed partial class OnlineGameState
{
    public void Buy(string itemId, int amount, Action<string> done = null, string shop = null, bool fromShelf = false)
    {
        if (api == null) { done?.Invoke("Chưa đăng nhập."); return; }
        StartCoroutine(AtCurrentSpot(api.Buy(itemId, amount, (snapshot, error) =>
        {
            ApplyResult(snapshot, error);
            done?.Invoke(error);
        }, shop, fromShelf)));
    }

    public void BuyBackpack(Action<string> done = null)
    {
        if (api == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(AtCurrentSpot(api.BuyBackpack((snapshot, error) =>
        {
            ApplyResult(snapshot, error);
            done?.Invoke(error);
        })));
    }

    public void Sell(int slot, string itemId, int amount, Action<string> done = null, string shop = null)
    {
        if (api == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(AtCurrentSpot(api.Sell(slot, itemId, amount, (snapshot, error) =>
        {
            ApplyResult(snapshot, error);
            done?.Invoke(error);
        }, shop)));
    }

    /// <summary>
    /// Shops only trade with a farmer the server knows is inside them: send the current spot
    /// first, so buying right after walking in is not refused by a presence sync still in flight.
    /// </summary>
    private IEnumerator AtCurrentSpot(IEnumerator request)
    {
        yield return PushPresence();
        yield return request;
    }

    /// <summary>Pays the 500g desert bus fare at the bus stop.</summary>
    internal void BuyBusTicket(Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(AtCurrentSpot(api.BuyBusTicket((snapshot, error) =>
        {
            ApplyResult(snapshot, error);
            done?.Invoke(error);
        })));
    }

    public void Ship(int slot, string itemId, int amount, Action<string> done = null)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.Ship(slot, itemId, amount, (snapshot, error) =>
        {
            if (string.IsNullOrEmpty(error)) ApplyResult(snapshot, null);
            done?.Invoke(error);
        }));
    }

    public void RetrieveLastShipped(Action<string> done = null)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.RetrieveLastShipped((snapshot, error) =>
        {
            if (string.IsNullOrEmpty(error)) ApplyResult(snapshot, null);
            done?.Invoke(error);
        }));
    }

    /// <summary>Joja membership (project -1) or one Community Development project (0-4).</summary>
    internal void JojaPurchase(int project, Action<string> done)
    {
        if (api == null || !api.IsSignedIn || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(PushThenJoja(project, done));
    }

    private IEnumerator PushThenJoja(int project, Action<string> done)
    {
        // The server checks the farmer stands at Morris's desk.
        yield return PushPresence();
        Action<OnlineGameSnapshot, string> apply = (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done?.Invoke(error);
        };
        yield return project < 0 ? api.JoinJoja(apply) : api.BuyJojaProject(project, apply);
    }

    internal void LoadShop(string shop, Action<StartupApiClient.ShopOfferList, string> done)
    {
        if (api == null || Snapshot == null) { done(null, "Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.LoadShop(shop, done));
    }

    internal void CrackGeode(int slot, string itemId, Action<OnlineGeodeReward, string> done)
    {
        if (api == null || Snapshot == null) { done(null, "Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.CrackGeode(slot, itemId, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            var reward = snapshot?.geodeReward;
            done(reward != null && reward.amount > 0 && !string.IsNullOrEmpty(reward.itemId) ? reward : null, error);
        }));
    }

    internal void UpgradeHouse(Action<string> done)
    {
        if (api == null || Snapshot == null) { done("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.UpgradeHouse((snapshot, error) =>
        {
            ApplyResult(snapshot, error);
            done(error);
        }));
    }

    /// <summary>Clint's letter is waiting: the tool at the blacksmith is ready and the letter unread.</summary>
    internal bool HasToolUpgradeMail => Snapshot?.ActiveToolUpgrade is OnlineToolUpgrade order &&
        Snapshot.gameDay >= order.readyDay && !order.mailRead;

    /// <summary>Opens the sewer grate with the Rusty Key (once; "OpenedSewer").</summary>
    internal void OpenSewer(Action<string> done)
    {
        if (api == null || Snapshot == null) { done("Chưa đăng nhập."); return; }
        StartCoroutine(api.OpenSewer((snapshot, error) =>
        {
            ApplyResult(snapshot, error);
            done(error);
        }));
    }

    /// <summary>Hands Pierre his Missing Stocklist (897): out-of-season seeds at 1.5x from then on.</summary>
    internal void GivePierreStocklist(Action<string> done)
    {
        if (api == null || Snapshot == null) { done("Chưa đăng nhập."); return; }
        StartCoroutine(AtCurrentSpot(api.GivePierreStocklist((snapshot, error) =>
        {
            ApplyResult(snapshot, error);
            done(error);
        })));
    }

    /// <summary>Marlon's "MarlonRecovery" letter: the item bought back yesterday is waiting.</summary>
    internal bool HasMarlonRecoveryMail => Snapshot?.recoveredItem is OnlineRecoveredItem item &&
        !string.IsNullOrEmpty(item.itemId) && Snapshot.gameDay >= item.readyDay;

    internal void ReadMarlonRecoveryMail(Action<string> done)
    {
        if (api == null || Snapshot == null) { done("Chưa đăng nhập."); return; }
        StartCoroutine(api.ReadMarlonRecoveryMail((snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done(error);
        }));
    }

    internal void ReadToolUpgradeMail(Action<string> done)
    {
        if (api == null || Snapshot == null) { done("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.ReadToolUpgradeMail((snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done(error);
        }));
    }

    internal void UpgradeTool(int slot, string itemId, bool collect, Action<string> done)
    {
        if (api == null || Snapshot == null) { done("Bạn chưa đăng nhập."); return; }
        if (collect && (Snapshot.ActiveToolUpgrade is not OnlineToolUpgrade order || Snapshot.gameDay < order.readyDay))
        {
            done(ApiErrorCodes.Tag("Công cụ của bạn chưa xong.", ApiErrorCodes.ToolNotReady));
            return;
        }
        StartCoroutine(api.UpgradeTool(slot, itemId, collect, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done(error);
        }));
    }
}
