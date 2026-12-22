using System;
using UnityEngine;

/// <summary>
/// The rod lent by a festival (Farmer.TemporaryItem = new FishingRod()): the farmer casts, waits and reels as always, but
/// the fish is GameLocation.getFish's of a festival map (Sunfish, 145), the server is not asked, there is no treasure or
/// experience, and what is landed goes to Event.caughtFish in place of the bag.
/// </summary>
public sealed partial class FishingController
{
    private const int FestivalFish = 145;
    private OnlineFishingRod loanedRod;
    private Action<int, bool> loanCatch;
    private bool loanFreeEnergy;

    internal bool OnLoan => loanCatch != null;

    /// <summary>Puts a Bamboo Pole with this gear into the farmer's hands; <paramref name="caught"/> gets each fish's size and whether the reel was perfect.</summary>
    /// <param name="freeEnergy">FishingGame.tick keeps Stamina full; the ice contest does not.</param>
    internal void BeginLoan(string bait, string tackle, bool freeEnergy, Action<int, bool> caught)
    {
        EndLoan();
        loanedRod = new OnlineFishingRod { upgradeLevel = 0, bait = bait, baitAmount = bait == null ? 0 : 99, tackle = tackle };
        loanFreeEnergy = freeEnergy;
        loanCatch = caught;
        var rod = ScriptableObject.CreateInstance<FishingRodData>();
        rod.itemId = "fishing_rod";
        rod.displayName = FishingRodGear.RodName(loanedRod);
        rod.kind = PlayerItemKind.FishingRod;
        rod.useAnimation = FarmerAnimationAction.Fishing;
        rod.hasUseAnimation = true;
        inventory.Loan = new InventorySlot
        {
            itemData = rod, amount = 1, displayName = rod.displayName, kind = rod.kind, hasUseAnimation = true, useAnimation = rod.useAnimation
        };
    }

    /// <summary>FishingRod.doneFishing and TemporaryItem = null.</summary>
    internal void EndLoan()
    {
        if (loanCatch == null) return;
        if (State != FishingState.Inactive) { StopAllCoroutines(); CancelFishing(); }
        loanCatch = null;
        loanedRod = null;
        ItemData rod = inventory.Loan?.itemData;
        inventory.Loan = null;
        if (rod != null) Destroy(rod);
    }

    /// <summary>FishingRod.startMinigameEndFunction: the size's fraction, in inches as BobberBar makes it.</summary>
    private void HookLoanFish()
    {
        targetFish = FishDatabase.GetFish(FestivalFish);
        if (targetFish == null) { CancelFishing(); return; }
        int low = 1 + (characterStats == null ? 0 : characterStats.FishingBonus) / 2;
        float roll = clearWaterDistance / 5f * (random.Next(low, Mathf.Max(6, low)) / 5f);
        float fraction = Mathf.Clamp01(roll * (1f + random.Next(-10, 11) / 100f));
        caughtFishSize = (int)(targetFish.minSize + (targetFish.maxSize - targetFish.minSize) * fraction) + 1;
        caughtAmount = 1;
        hookedAttempt = new StartupApiClient.FishAttemptResult
        {
            size = caughtFishSize, amount = 1, gear = new StartupApiClient.FishingGearUse { bait = loanedRod.bait, tackle = loanedRod.tackle }
        };
        hitStartedAt = Time.time;
        GameAudio.Play("FishHit");
    }

    /// <summary>FishingRod.playerCaughtFishEndFunction at a festival: Event.caughtFish, and the rod is ready again.</summary>
    private void FinishLoanCatch()
    {
        int size = caughtFishSize;
        bool perfect = wasPerfectCatch;
        var caught = loanCatch;
        EndFishingSession();
        caught?.Invoke(size, perfect);
    }
}
