using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>
/// What each villager says at a festival: their own line from Data/Festivals (FestivalDialogue.json,
/// keyed by calendar id), picked for the year like Event.GetFestivalDataForYear ("Name", "Name_y2", ...).
/// </summary>
internal static class FestivalDialogue
{
    private static Dictionary<string, Dictionary<string, string>> lines;

    /// <summary>The villager's line at <paramref name="festivalId"/> in <paramref name="year"/>, or null.</summary>
    internal static string For(string festivalId, string name, int year)
    {
        lines ??= Load();
        if (!lines.TryGetValue(festivalId, out var festival) || !festival.ContainsKey(name)) return null;
        int years = 1;
        while (festival.ContainsKey($"{name}_y{years + 1}")) years++;
        int which = Mathf.Max(1, year) % years;
        if (which == 0) which = years;
        return which > 1 ? festival[$"{name}_y{which}"] : festival[name];
    }

    private static Dictionary<string, Dictionary<string, string>> Load()
    {
        var asset = Resources.Load<TextAsset>("DailyEvents/FestivalDialogue");
        return asset == null
            ? new Dictionary<string, Dictionary<string, string>>()
            : JsonConvert.DeserializeObject<Dictionary<string, Dictionary<string, string>>>(asset.text);
    }
}
