using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Preserved goods, sprinklers, fences, floors and readable item names shared with the server
/// (Resources/Data/Artisan.json). What machines do is in MachineRules.
/// </summary>
internal static class ArtisanData
{
    [Serializable] internal sealed class NamedItem { public string id, name, category; }
    [Serializable] internal sealed class Preserve { public string name; public float multiplier; public int add; }
    [Serializable] internal sealed class PreserveSet { public Preserve wine, juice, jelly, pickles, honey, roe, agedRoe; }
    [Serializable] internal sealed class Sprinkler { public string id, range; }
    [Serializable] internal sealed class FenceInfo { public string id, texture; public bool gate; }
    [Serializable] internal sealed class Floor { public string id; public int floor; }
    [Serializable] internal sealed class LightInfo { public string id; public float radius; }

    [Serializable]
    private sealed class File
    {
        public NamedItem[] items;
        public PreserveSet preserves;
        public Sprinkler[] sprinklers;
        public FenceInfo[] fences;
        public Floor[] floors;
        public LightInfo[] lights;
    }

    private static File data;
    private static Dictionary<string, string> names;

    private static File Data
    {
        get
        {
            if (data != null) return data;
            var asset = Resources.Load<TextAsset>("Data/Artisan");
            data = asset != null ? JsonUtility.FromJson<File>(asset.text) : new File();
            names = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (NamedItem item in data.items ?? Array.Empty<NamedItem>())
                if (item?.id != null) names[item.id] = item.name;
            return data;
        }
    }

    internal static string Name(string itemId)
    {
        _ = Data;
        return itemId != null && names.TryGetValue(itemId, out string name) ? name : null;
    }

    /// <summary>The price rule of a preserve output (the server's PreserveOutputs), or null.</summary>
    internal static Preserve PreserveRuleFor(string outputId)
    {
        var set = Data.preserves;
        if (set == null) return null;
        return outputId switch
        {
            "object_348" => set.wine, "object_350" => set.juice, "object_344" => set.jelly,
            "object_342" => set.pickles, "object_340" => set.honey, "object_812" => set.roe,
            "object_447" => set.agedRoe, _ => null
        };
    }

    /// <summary>Tapper (105) and Heavy Tapper (264).</summary>
    internal static bool IsTapper(string itemId) => itemId is "big_craftable_105" or "big_craftable_264";
    internal static bool IsSprinkler(string itemId) =>
        Array.Exists(Data.sprinklers ?? Array.Empty<Sprinkler>(), item => item.id == itemId);
    /// <summary>"plus", "square1" or "square2" for a sprinkler, null for anything else.</summary>
    internal static string SprinklerRange(string itemId) =>
        Array.Find(Data.sprinklers ?? Array.Empty<Sprinkler>(), item => item.id == itemId)?.range;
    internal static FenceInfo Fence(string itemId) =>
        itemId == null ? null : Array.Find(Data.fences ?? Array.Empty<FenceInfo>(), item => item.id == itemId);
    internal static int FloorIndex(string itemId) =>
        itemId == null ? -1 : Array.Find(Data.floors ?? Array.Empty<Floor>(), item => item.id == itemId)?.floor ?? -1;
    internal static float LightRadius(string itemId) =>
        Array.Find(Data.lights ?? Array.Empty<LightInfo>(), item => item.id == itemId)?.radius ?? 0f;

    /// <summary>"Rượu {0}" for wine made from a source item, or null when the id is not a preserved good.</summary>
    internal static string PreservedName(string itemId, Func<string, string> nameOf)
    {
        int hash = itemId?.IndexOf('#') ?? -1;
        if (hash <= 0) return null;
        string output = itemId.Substring(0, hash), source = itemId.Substring(hash + 1);
        Preserve rule = output switch
        {
            "object_348" => Data.preserves?.wine,
            "object_350" => Data.preserves?.juice,
            "object_344" => Data.preserves?.jelly,
            "object_342" => Data.preserves?.pickles,
            "object_340" => Data.preserves?.honey,
            "object_812" => Data.preserves?.roe,
            "object_447" => Data.preserves?.agedRoe,
            _ => null
        };
        return rule == null ? null : string.Format(rule.name, nameOf(source) ?? source);
    }
}
