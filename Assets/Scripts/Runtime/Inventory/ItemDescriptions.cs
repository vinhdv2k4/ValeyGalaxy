using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>
/// The description under an item's name (Data/ObjectInformation field 5, BigCraftablesInformation, weapons, hats,
/// Boots, tools), in Vietnamese, keyed as <see cref="ItemNames"/>; objects by "object_" and their index.
/// </summary>
internal static class ItemDescriptions
{
    private static Dictionary<string, string> texts;

    /// <summary>Item.getDescription; empty when there is none.</summary>
    internal static string Of(ItemData item)
    {
        if (item == null) return "";
        // Object.needsToBeDonated: artifacts and minerals say nothing before the museum has one (Object.cs.13078).
        int index = ItemCatalogInfo.ObjectOf(item.itemId).Index;
        var online = LocationManager.LocalFarmerComponent<OnlineGameState>();
        if (index >= 0 && online?.Snapshot != null && MuseumPieces.CanDonate("object_" + index, online.Snapshot.museumDonations))
            return "Gunther có thể cho bạn biết thêm nếu bạn tặng nó cho bảo tàng.";
        if (Get(item, index) is string text) return text;
        return string.IsNullOrWhiteSpace(item.description) || item.description == item.displayName ? "" : item.description;
    }

    /// <summary>Data/ObjectInformation's own description of an object, whatever the museum has.</summary>
    internal static string OfObject(int index)
    {
        texts ??= Load();
        return texts.TryGetValue("object_" + index, out string text) ? text : "";
    }

    private static string Get(ItemData item, int index)
    {
        texts ??= Load();
        string id = ItemQuality.BaseId(item.itemId) ?? "";
        int preserve = id.IndexOf('#');
        if (preserve > 0) id = id.Substring(0, preserve);
        if (index >= 0 && texts.TryGetValue("object_" + index, out string text)) return text;
        if (id.StartsWith("ring_", StringComparison.Ordinal)) id = "object_" + id.Substring(5);
        else if (id.StartsWith("furniture", StringComparison.Ordinal)) id = "furniture";
        else if (item.kind == PlayerItemKind.FishingRod) id = Rod?.upgradeLevel == 1 ? "training_rod" : "fishing_rod";
        else if (id == "scythe") id = "weapon_47";
        else id = id switch
        {
            "tool_MilkPail" => "milk_pail", "tool_Shears" => "shears", "tool_Pan" => "pan",
            "tool_ReturnScepter" => "return_scepter", "tool_Lantern" => "lantern", _ => id
        };
        return texts.TryGetValue(id, out text) ? text : null;
    }

    /// <summary>The farmer's rod with what hangs on it; every rod in the bag is this one.</summary>
    internal static OnlineFishingRod Rod => LocationManager.LocalFarmerComponent<OnlineGameState>()?.Snapshot?.fishingRod;

    private static Dictionary<string, string> Load()
    {
        var asset = Resources.Load<TextAsset>("Data/ItemDescriptions");
        if (asset == null) return new Dictionary<string, string>(StringComparer.Ordinal);
        return JsonConvert.DeserializeObject<Dictionary<string, string>>(asset.text) ??
            new Dictionary<string, string>(StringComparer.Ordinal);
    }
}
