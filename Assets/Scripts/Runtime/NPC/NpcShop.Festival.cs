using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Festival booths (Data/Shops "Festival_*") in the regular ShopMenu: the stock and prices come
/// from the server, which only sells during the festival to a farmer at it. The shop name is
/// "Festival:" + the calendar festival id.
/// </summary>
public sealed partial class NpcShop
{
    private const string FestivalPrefix = "Festival:";

    // Calendar festival id → who runs the booth (empty: a boat or travelling merchant, no portrait).
    private static readonly Dictionary<string, string> FestivalKeepers = new(StringComparer.Ordinal)
    {
        ["egg_festival"] = "Pierre", ["flower_dance"] = "Pierre", ["luau"] = "Pierre", ["jellies"] = "Pierre",
        ["spirits_eve"] = "Pierre", ["winter_star"] = "Pierre", ["ice_festival"] = "", ["night_market"] = "",
        // The Night Market's other boats (BeachNightMarket.checkAction 70 and 399).
        ["night_market.magic"] = "", ["night_market.traveler"] = "",
        // The fair's star token booth (ShopMenu currency 1).
        ["fair"] = ""
    };

    private Sprite festivalPortrait;
    private static readonly Rect StarTokenIcon = new(338, 400, 8, 8);

    /// <summary>The fair's booth prices in star tokens instead of gold.</summary>
    private bool IsStarTokenShop => shopName == FestivalPrefix + "fair";

    private static int StarTokens =>
        UnityEngine.Object.FindFirstObjectByType<OnlineGameState>()?.Snapshot?.dailyEvents?.starTokens ?? 0;

    internal static bool HasFestivalShop(string festivalId) =>
        festivalId != null && FestivalKeepers.ContainsKey(festivalId);

    /// <summary>The villager whose booth this is, or null when the festival has none.</summary>
    internal static string FestivalKeeper(string festivalId) =>
        festivalId != null && FestivalKeepers.TryGetValue(festivalId, out string keeper) && keeper.Length > 0 ? keeper : null;

    private static bool IsFestivalShop(string shop) => shop != null && shop.StartsWith(FestivalPrefix, StringComparison.Ordinal);

    /// <summary>Opens the booth of <paramref name="festivalId"/> with its keeper's portrait.</summary>
    internal static bool OpenFestival(string festivalId, PlayerInventory playerInventory)
    {
        if (!HasFestivalShop(festivalId) || !Open(FestivalPrefix + festivalId, null, playerInventory, false)) return false;
        string keeper = FestivalKeeper(festivalId);
        var definition = keeper == null ? null :
            Resources.Load<NpcCatalog>("NpcCatalog")?.characters.Find(npc => npc.name == keeper);
        instance.festivalPortrait = definition != null ? NpcSprites.PortraitFrame(definition.portrait, 0) : null;
        return true;
    }

    /// <summary>The shopkeeper's portrait: the villager at the counter, or the festival booth's keeper.</summary>
    private Sprite KeeperPortrait => keeper != null ? keeper.Portrait : festivalPortrait;
}
