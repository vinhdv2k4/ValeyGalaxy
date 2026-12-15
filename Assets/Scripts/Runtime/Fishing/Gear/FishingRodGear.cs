using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Bait and tackle on the farmer's rod (FishingRod.attach): which items count as gear, what the
/// inventory does when gear is dropped on the rod or the rod is right-clicked, and the effects
/// the attached pieces have on the bite and the minigame.
/// </summary>
internal static class FishingRodGear
{
    internal const string Bait = "object_685", MagnetBait = "object_703", WildBait = "object_774", MagicBait = "object_908";
    internal const string Spinner = "object_686", DressedSpinner = "object_687", BarbedHook = "object_691",
        LeadBobber = "object_692", TreasureHunter = "object_693", TrapBobber = "object_694", CorkBobber = "object_695",
        CuriosityLure = "object_856", QualityBobber = "object_877";

    private static readonly HashSet<string> Baits = new(StringComparer.Ordinal) { Bait, MagnetBait, WildBait, MagicBait };
    private static readonly HashSet<string> Tackles = new(StringComparer.Ordinal)
        { Spinner, DressedSpinner, BarbedHook, LeadBobber, TreasureHunter, TrapBobber, CorkBobber, CuriosityLure, QualityBobber };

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

    /// <summary>
    /// FishingRod.calculateTimeUntilFishingBite in seconds: Random(600, 30000 - 250 x level - 5000 Spinner / 10000
    /// Dressed Spinner) ms, x0.75 on the cast itself, x0.5 with any bait and x0.75 more with Wild Bait, at least 500 ms.
    /// </summary>
    internal static float BiteSeconds(OnlineFishingRod rod, int fishingLevel, bool firstCast, System.Random random)
    {
        int spinner = rod?.tackle == Spinner ? 5000 : rod?.tackle == DressedSpinner ? 10000 : 0;
        int max = 30000 - 250 * fishingLevel - spinner;
        float ms = max > 600 ? random.Next(600, max) : 600;
        if (firstCast) ms *= 0.75f;
        if (rod?.bait != null)
        {
            ms *= 0.5f;
            if (rod.bait == WildBait) ms *= 0.75f;
        }
        return Mathf.Max(500f, ms) / 1000f;
    }
}
