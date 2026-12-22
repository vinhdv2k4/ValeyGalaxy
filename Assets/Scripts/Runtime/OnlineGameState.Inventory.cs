using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Bag and chest requests: transfers, organizing, food and fish catches.</summary>
public sealed partial class OnlineGameState
{
    public void CreateChest(string name, int tileX, int tileY, Action<string> done = null)
    {
        if (api == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.CreateChest(name, "FarmHouse", tileX, tileY,
            (snapshot, error) => { ApplyResult(snapshot, error); done?.Invoke(error); }));
    }

    public void PlaceExistingChest(string chestId, int tileX, int tileY, Action<string> done = null)
    {
        if (api == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.PlaceExistingChest(chestId, "FarmHouse", tileX, tileY,
            (snapshot, error) => { ApplyResult(snapshot, error); done?.Invoke(error); }));
    }

    public void Transfer(string fromChestId, int fromSlot, string toChestId, int toSlot,
                         int amount, Action<string> done = null)
    {
        if (api == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.Transfer(fromChestId, fromSlot, toChestId, toSlot, amount,
            (snapshot, error) => { ApplyResult(snapshot, error); done?.Invoke(error); }));
    }

    public void SwapInventory(int fromSlot, int toSlot, Action<string> done = null)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.SwapInventory(fromSlot, toSlot, (snapshot, error) =>
        {
            ApplyResult(snapshot, error);
            done?.Invoke(error);
        }));
    }

    /// <summary>Chest menu: "quick-move" a stack across, "fill-stacks" or "organize" the chest.</summary>
    internal void ChestAction(string action, string chestId, bool fromChest, int slot, int amount, Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(api.ChestAction(action, chestId, fromChest, slot, amount, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done?.Invoke(error);
        }));
    }

    internal void ColorChest(string chestId, int color, Action<string> done) =>
        CoopRequest(api?.ColorChest(chestId, color, Finish(done)), done);

    /// <summary>The fishing treasure's menu, when there is one with something in it.</summary>
    internal void OpenTreasureChest() => chests?.OpenTreasure();

    /// <summary>A step of the Junimo notes (CommunityBundles.cs): read, donate, take-one, return, purchase or claim.</summary>
    internal void BundleAction(string action, int bundle, int slot, Action<string> done, bool toHand = false)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(PushThenBundle(action, bundle, slot, toHand, done));
    }

    private IEnumerator PushThenBundle(string action, int bundle, int slot, bool toHand, Action<string> done)
    {
        // The server checks the farmer stands at the note or the chest of missed rewards.
        if (action is "read" or "claim") yield return PushPresence();
        yield return api.BundleAction(action, bundle, slot, toHand, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done?.Invoke(error);
        });
    }

    /// <summary>JunimoNoteMenu.openRewardsMenu, or with area -1 the Community Center's chest of missed rewards.</summary>
    internal void OpenBundleRewards(int area, Action closed) => chests?.OpenRewards(area, closed);

    /// <summary>Farmer.shiftToolbar: turns the whole bag by one row of twelve.</summary>
    internal void ShiftToolbar(bool right, Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.ShiftToolbar(right, (snapshot, error) =>
        {
            ApplyResult(snapshot, error);
            done?.Invoke(error);
        }));
    }

    /// <summary>EmoteSelector: an emote for one of the emote menu's eight places.</summary>
    internal void SetEmoteFavorite(int index, string emote, Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.SetEmoteFavorite(index, emote, (snapshot, error) =>
        {
            ApplyResult(snapshot, error);
            done?.Invoke(error);
        }));
    }

    internal void OrganizeInventory(Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.OrganizeInventory((snapshot, error) =>
        {
            ApplyResult(snapshot, error);
            done?.Invoke(error);
        }));
    }

    public void DiscardInventory(int slot, string itemId, Action<string> done = null)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        long moneyBefore = Snapshot?.money ?? 0;
        StartCoroutine(api.DiscardInventory(slot, itemId, (snapshot, error) =>
        {
            ApplyResult(snapshot, error);
            long refund = error == null && snapshot != null ? snapshot.money - moneyBefore : 0;
            if (refund > 0) HudToast.Show("Thùng rác hoàn lại +" + refund + "g");
            done?.Invoke(error);
        }));
    }

    /// <summary>Puts the piece on the cursor on a museum table; done gets the error, or null.</summary>
    internal void DonateToMuseum(string itemId, int tileX, int tileY, Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(api.DonateToMuseum(-1, itemId, tileX, tileY, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done?.Invoke(error);
        }));
    }

    /// <summary>Moves a donated piece to another museum table; done gets the error, or null.</summary>
    internal void ArrangeMuseum(int piece, int tileX, int tileY, Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(api.ArrangeMuseum(piece, tileX, tileY, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done?.Invoke(error);
        }));
    }

    /// <summary>Gunther's reward menu (LibraryMuseum "Museum_Collect").</summary>
    internal void OpenMuseumRewards() => chests?.OpenMuseumRewards();

    /// <summary>Takes one museum reward; done gets the error, or null.</summary>
    internal void ClaimMuseumReward(string key, Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(api.ClaimMuseumReward(key, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done?.Invoke(error);
        }));
    }

    /// <summary>Server trừ một viên trong túi đạn; viên đạn đã bay trên client từ trước.</summary>
    internal void FireSlingshot(string itemId)
    {
        if (api == null || Snapshot == null) return;
        StartCoroutine(api.FireSlingshot(itemId, (snapshot, error) => ApplyResult(snapshot, error)));
    }

    internal void LoadSlingshot(int slot, Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.LoadSlingshot(slot, (snapshot, error) => { ApplyResult(snapshot, error); done?.Invoke(error); }));
    }

    internal void UnloadSlingshot(Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.UnloadSlingshot((snapshot, error) => { ApplyResult(snapshot, error); done?.Invoke(error); }));
    }

    public void ConsumeFood(int slot, string itemId, Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.ConsumeFood(slot, itemId, (snapshot, error) =>
        {
            ApplyResult(snapshot, error);
            done?.Invoke(error);
        }));
    }

    public void BeginFishAttempt(string location, Vector2Int bobberTile, int waterDepth, bool splash,
        Action<StartupApiClient.FishAttemptResult, string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke(null, "Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.BeginFishAttempt(location, bobberTile.x, bobberTile.y, waterDepth,
            PlacedObjectsView.MinuteOfDay(), splash, (attempt, error) =>
        {
            // Hooking a fish used bait and tackle; keep the rod in step until the next snapshot.
            if (attempt?.rod != null && Snapshot != null) Snapshot.fishingRod = attempt.rod;
            done?.Invoke(attempt, error);
        }));
    }

    /// <summary>Wears bag slot <paramref name="fromSlot"/> in <paramref name="slot"/>, or (fromSlot -1) takes it off.</summary>
    internal void Equip(EquipmentSlot slot, int fromSlot, Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.Equip(EquipmentSlots.Key(slot), fromSlot, (snapshot, error) => { ApplyResult(snapshot, error); done?.Invoke(error); }));
    }

    internal ItemData EquippedItem(EquipmentSlot slot)
    {
        string id = EquipmentSlots.Worn(Snapshot?.equipment, slot);
        return string.IsNullOrEmpty(id) ? null : ResolveItem(id);
    }

    /// <summary>Puts the bait or tackle in a bag slot on the rod.</summary>
    public void AttachFishingGear(int slot, Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.AttachFishingGear(slot, (snapshot, error) => { ApplyResult(snapshot, error); done?.Invoke(error); }));
    }

    /// <summary>Takes the "bait" or "tackle" off the rod into the bag.</summary>
    public void DetachFishingGear(string part, Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.DetachFishingGear(part, (snapshot, error) => { ApplyResult(snapshot, error); done?.Invoke(error); }));
    }

    /// <summary>Opens the chest the server put in this fishing attempt.</summary>
    public void OpenFishingTreasure(string attemptId, int clearWaterDistance, Action<OnlineFishingTreasure, string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke(null, "Bạn chưa đăng nhập."); return; }
        if (string.IsNullOrEmpty(attemptId)) { done?.Invoke(null, ApiErrorCodes.Tag("Lượt câu không hợp lệ.", ApiErrorCodes.InvalidRequest)); return; }
        StartCoroutine(api.OpenFishingTreasure(attemptId, clearWaterDistance, (snapshot, error) =>
        {
            ApplyResult(snapshot, error);
            done?.Invoke(string.IsNullOrEmpty(error) ? snapshot?.fishingTreasure : null, error);
        }));
    }

    /// <summary>How each reeled-in attempt ended, kept so a retry (a fish dropped by a full bag) sends the same.</summary>
    private readonly Dictionary<string, (int Size, bool Perfect, bool Treasure)> fishOutcomes = new();

    /// <summary>The landed fish of the last catch request (size, quality, record), or null.</summary>
    internal OnlineFishCatch LastFishCatch { get; private set; }

    public void SaveFishCatch(ItemData fish, string attemptId, Action<string> done)
    {
        var outcome = attemptId != null && fishOutcomes.TryGetValue(attemptId, out var known) ? known : (0, false, false);
        SaveFishCatch(fish, attemptId, outcome.Item1, outcome.Item2, outcome.Item3, done);
    }

    /// <param name="size">The length when the minigame ended.</param>
    /// <param name="perfect">The fish never left the bar.</param>
    /// <param name="treasureCaught">The attempt's chest was reeled in.</param>
    public void SaveFishCatch(ItemData fish, string attemptId, int size, bool perfect, bool treasureCaught,
        Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        if (fish == null || string.IsNullOrEmpty(fish.itemId) || string.IsNullOrEmpty(attemptId))
        { done?.Invoke(ApiErrorCodes.Tag("Cá không hợp lệ.", ApiErrorCodes.InvalidRequest)); return; }
        catalog.Register(fish);
        fishOutcomes[attemptId] = (size, perfect, treasureCaught);
        StartCoroutine(api.SaveFishCatch(attemptId, size, perfect, treasureCaught, (snapshot, error) =>
        {
            if (string.IsNullOrEmpty(error)) LastFishCatch = snapshot?.fishCatch;
            ApplyResult(snapshot, error);
            done?.Invoke(error);
        }));
    }
}
