using System;
using System.Collections.Generic;

/// <summary>
/// Bait and tackle on the farmer's rod (FishingRod.attach): which items count as gear, what the
/// inventory does when gear is dropped on the rod or the rod is right-clicked, and the effects
/// the attached pieces have on the bite and the minigame.
/// </summary>
internal static class FishingRodGear
{
    internal const string Bait = "object_685", MagnetBait = "object_703", WildBait = "object_774", MagicBait = "object_908";
    internal const string Spinner = "object_686", DressedSpinner = "object_687", BarbedHook = "object_691",
        LeadBobber = "object_692", TreasureHunter = "object_693", TrapBobber = "object_694", CorkBobber = "object_695";

    private static readonly HashSet<string> Baits = new(StringComparer.Ordinal) { Bait, MagnetBait, WildBait, MagicBait };
    private static readonly HashSet<string> Tackles = new(StringComparer.Ordinal)
        { Spinner, DressedSpinner, BarbedHook, LeadBobber, TreasureHunter, TrapBobber, CorkBobber };

    internal static bool IsBait(string itemId) => itemId != null && Baits.Contains(itemId);
    internal static bool IsTackle(string itemId) => itemId != null && Tackles.Contains(itemId);
    internal static bool IsGear(string itemId) => IsBait(itemId) || IsTackle(itemId);
    internal static bool IsRod(IReadOnlyItemSlot slot) => slot?.Data != null && slot.Data.kind == PlayerItemKind.FishingRod;

    internal static string RodName(OnlineFishingRod rod) => rod?.upgradeLevel switch
    {
        >= 3 => "Cần câu Iridium",
        2 => "Cần câu Fiberglass",
        1 => "Cần câu tập",
        _ => "Cần câu tre"
    };

    /// <summary>Drops the held gear (bag slot <paramref name="fromSlot"/>) onto the rod.</summary>
    internal static void Attach(OnlineGameState online, int fromSlot, Action<string> done)
    {
        if (online == null) { done?.Invoke("Đăng nhập để gắn đồ câu."); return; }
        GameAudio.Play("button1");
        online.AttachFishingGear(fromSlot, error =>
        {
            if (string.IsNullOrEmpty(error)) GameAudio.Play("dwop");
            done?.Invoke(error);
        });
    }

    /// <summary>Right-click on the rod: takes the bait off first, then the tackle; otherwise describes the rod.</summary>
    internal static void Detach(OnlineGameState online, Action<string> done)
    {
        OnlineFishingRod rod = online?.Snapshot?.fishingRod;
        string part = rod?.bait != null ? "bait" : rod?.tackle != null ? "tackle" : null;
        if (part == null) { done?.Invoke(Describe(rod, online)); return; }
        online.DetachFishingGear(part, error =>
        {
            if (string.IsNullOrEmpty(error)) GameAudio.Play("coin");
            done?.Invoke(error);
        });
    }

    internal static string Describe(OnlineFishingRod rod, OnlineGameState online)
    {
        string name = RodName(rod);
        if (rod == null || !rod.HoldsBait) return name + ": chưa gắn được mồi (mua cần Fiberglass ở chỗ Willy).";
        string bait = rod.bait == null ? "trống" : $"{online?.ResolveItem(rod.bait)?.displayName ?? rod.bait} x{rod.baitAmount}";
        string text = $"{name} — mồi: {bait}";
        if (rod.HoldsTackle)
            text += rod.tackle == null ? ", phao: trống"
                : $", phao: {online?.ResolveItem(rod.tackle)?.displayName ?? rod.tackle} ({20 - rod.tackleUses} lần)";
        return text + ".";
    }

    // ── Effects (FishingRod.calculateTimeUntilFishingBite, BobberBar ctor/update) ──────────────

    /// <summary>Scales the wait for a bite: bait halves it; spinners shave the longest waits.</summary>
    internal static (float Min, float Max) BiteWindow(OnlineFishingRod rod, float min, float max)
    {
        // Spinner -5 s and Dressed Spinner -10 s from the original 30 s maximum.
        if (rod?.tackle == Spinner) max -= (max - min) * (5f / 30f);
        else if (rod?.tackle == DressedSpinner) max -= (max - min) * (10f / 30f);
        if (rod?.bait != null) { min *= 0.5f; max *= 0.5f; }
        return (min, max);
    }
}
