using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>
/// DescriptionElement.loadDescriptionElement: turns the server's quest text keys and arguments
/// into Vietnamese text (Resources/Quests/QuestStrings.json), naming items, villagers and monsters.
/// </summary>
internal static class QuestTextRenderer
{
    private static Dictionary<string, string> strings;

    internal static string String(string key)
    {
        strings ??= Load();
        return strings.TryGetValue(key ?? "", out string value) ? value : key ?? "";
    }

    /// <summary>A quest description: the parts joined, "^" read as a line break.</summary>
    internal static string Description(OnlineQuestText[] parts) =>
        Join(parts).Replace('^', '\n');

    /// <summary>What a villager says: kept in dialogue form ($h, #$b#, @) for NpcDialogue.Parse.</summary>
    internal static string Dialogue(OnlineQuestText[] parts) => Join(parts);

    private static string Join(OnlineQuestText[] parts)
    {
        if (parts == null) return "";
        var text = new StringBuilder();
        foreach (var part in parts) text.Append(Render(part?.key, part?.args));
        return NpcNames.Localize(Gendered(text.ToString()));
    }

    internal static string Render(string key, string[] args)
    {
        if (string.IsNullOrEmpty(key)) return "";
        string template = String(key);
        if (args == null || args.Length == 0) return template;
        object[] values = args.Select(Argument).Cast<object>().ToArray();
        try { return string.Format(template, values); }
        catch (System.FormatException) { return template; }
    }

    private static string Argument(string arg)
    {
        if (string.IsNullOrEmpty(arg)) return "";
        if (arg == "farmer") return StartupSession.Farmer?.name ?? "farmer";
        int colon = arg.IndexOf(':');
        if (colon < 0) return arg;
        string value = arg.Substring(colon + 1);
        switch (arg.Substring(0, colon))
        {
            case "item": return ItemName(value);
            case "npc": return NpcNames.Of(value);
            case "monster": return value;
            case "text":
                // A nested element, its own arguments after "|".
                string[] nested = value.Split('|');
                return Render(nested[0], nested.Skip(1).ToArray());
            default: return arg;
        }
    }

    internal static string ItemName(string itemId)
    {
        var online = Object.FindFirstObjectByType<OnlineGameState>();
        string name = online != null ? online.ResolveItem(itemId)?.displayName : null;
        return string.IsNullOrEmpty(name) ? ItemNames.Get(itemId) ?? itemId : name;
    }

    /// <summary>The ${male¦female}$ choices in a string, picked for the farmer.</summary>
    private static string Gendered(string text)
    {
        bool male = StartupSession.Farmer == null || StartupSession.Farmer.gender != 1;
        int start;
        while ((start = text.IndexOf("${", System.StringComparison.Ordinal)) >= 0)
        {
            int end = text.IndexOf("}$", start, System.StringComparison.Ordinal);
            if (end < 0) break;
            string[] options = text.Substring(start + 2, end - start - 2).Split('¦');
            string chosen = options.Length > 1 && !male ? options[1] : options[0];
            text = text.Substring(0, start) + chosen + text.Substring(end + 2);
        }
        return text;
    }

    private static Dictionary<string, string> Load()
    {
        var asset = Resources.Load<TextAsset>("Quests/QuestStrings");
        return asset == null ? new Dictionary<string, string>()
            : JsonConvert.DeserializeObject<Dictionary<string, string>>(asset.text) ?? new Dictionary<string, string>();
    }
}
