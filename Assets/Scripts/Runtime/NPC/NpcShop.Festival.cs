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

    // ShopMenu.draw: the currency icon is Cursors (193 + currency * 9, 373).
    private static readonly Rect StarTokenIcon = new(202, 373, 9, 10);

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

    /// <summary>
    /// Opens the booth of <paramref name="festivalId"/>. Event.checkAction opens its ShopMenu without an owner, so
    /// there is no portrait and no line.
    /// </summary>
    internal static bool OpenFestival(string festivalId, PlayerInventory playerInventory) =>
        HasFestivalShop(festivalId) && Open(FestivalPrefix + festivalId, null, playerInventory, false);
}
