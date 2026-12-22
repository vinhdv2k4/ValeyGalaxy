using System.Collections.Generic;
using System.Text.RegularExpressions;

/// <summary>
/// The villagers' names as the player sees them. Internal ids (schedules, dialogue files, the
/// server's friendship rows, saves) keep the original keys; only displayed text is renamed, so old
/// saves and server data keep working. <see cref="Localize"/> also renames villagers mentioned
/// inside dialogue, letters, quests and map labels ("Pierre's" becomes "Lộc's").
/// </summary>
public static class NpcNames
{
    private static readonly Dictionary<string, string> Display = new()
    {
        ["Abigail"] = "Linh",
        ["Alex"] = "Khang",
        ["Caroline"] = "Hạnh",
        ["Clint"] = "Thạch",
        ["Demetrius"] = "Viễn",
        ["Elliott"] = "Tùng",
        ["Emily"] = "Ngân",
        ["Evelyn"] = "Bà Cúc",
        ["George"] = "Ông Hòa",
        ["Gus"] = "Phúc",
        ["Haley"] = "Vy",
        ["Harvey"] = "Minh",
        ["Jas"] = "Bông",
        ["Jodi"] = "Lan",
        ["Kent"] = "Hùng",
        ["Leah"] = "Thảo",
        ["Lewis"] = "Định",
        ["Linus"] = "Mộc",
        ["Marnie"] = "Nga",
        ["Maru"] = "Trâm",
        ["Pam"] = "Loan",
        ["Penny"] = "Hiền",
        ["Pierre"] = "Lộc",
        ["Robin"] = "Đào",
        ["Sam"] = "Tú",
        ["Sandy"] = "Cát",
        ["Sebastian"] = "Đăng",
        ["Shane"] = "Sơn",
        ["Vincent"] = "Bin",
        ["Willy"] = "Hải",
        ["Grandpa"] = "Ông nội",
    };

    // Whole words, case-sensitive: "a penny" or "sandy beach" stay as they are.
    private static readonly Regex Names = new(@"\b(" + string.Join("|", Display.Keys) + @")\b", RegexOptions.Compiled);
    private static readonly Dictionary<string, string> Cache = new();

    /// <summary>The name shown for an NPC id (the id itself for anyone not renamed).</summary>
    public static string Of(string id) =>
        id switch
        {
            // Not villagers, and common words in a text.
            "MrQi" or "Mister Qi" => "Ngài Qi",
            "Bear" => "Gấu",
            "Henchman" => "Yêu tinh",
            "Bouncer" => "Bảo vệ",
            _ => id != null && Display.TryGetValue(id, out string shown) ? shown : id
        };

    /// <summary>The text with every renamed villager's old name replaced.</summary>
    public static string Localize(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        if (Cache.TryGetValue(text, out string done)) return done;
        string renamed = Names.Replace(text, match => Display[match.Value]);
        if (Cache.Count > 4096) Cache.Clear();
        Cache[text] = renamed;
        return renamed;
    }
}
