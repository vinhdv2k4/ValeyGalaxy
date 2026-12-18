using System.Globalization;
using System.Text;

/// <summary>
/// The friendship numbers of Farmer.changeFriendship, Farmer.resetFriendshipsForNewDay and
/// Utility.GetMaximumHeartsForCharacter. There is no marriage in this game, so the spouse's own rules
/// (14 hearts, -20 a day, half the gift points) have nothing to act on.
/// </summary>
public static class NpcFriendshipRules
{
    public const int PointsPerHeart = 250;
    public const int WeeklyGiftBonus = 10;

    // Data/NPCDispositions field 5, "datable".
    private static readonly HashSet<string> Datables = new(StringComparer.Ordinal)
    {
        "Alex", "Elliott", "Harvey", "Sam", "Sebastian", "Shane",
        "Abigail", "Emily", "Haley", "Leah", "Maru", "Penny"
    };

    public static bool IsDatable(string npc) => Datables.Contains(npc);

    /// <summary>SocialPage.defaultFriendships: villagers every farmer knows from the first day.</summary>
    public static bool IsKnownFromTheStart(string npc) => npc is "Robin" or "Lewis";

    /// <summary>
    /// changeFriendship's ceiling, (hearts + 1) * 250 - 1: 8 hearts for a bachelor or bachelorette until
    /// the bouquet, 10 for everyone else.
    /// </summary>
    public static int MaximumPoints(string npc, bool dating) =>
        ((IsDatable(npc) && !dating ? 8 : 10) + 1) * PointsPerHeart - 1;

    /// <summary>Farmer.changeFriendship: the points after a change, between 0 and the ceiling.</summary>
    public static int Change(int points, int delta, string npc, bool dating) =>
        (int)Math.Clamp((long)points + delta, 0, MaximumPoints(npc, dating));

    /// <summary>
    /// Farmer.resetFriendshipsForNewDay for one villager the farmer did not talk to: -8 while dating under
    /// 10 hearts, then -2 under 10 hearts (under 8 for a bachelor or bachelorette not dated).
    /// </summary>
    public static int AfterSilentDay(int points, string npc, bool dating)
    {
        if (dating && points < 2500) points = Change(points, -8, npc, dating);
        int kept = IsDatable(npc) && !dating ? 2000 : 2500;
        return points < kept ? Change(points, -2, npc, dating) : points;
    }

    /// <summary>
    /// Dialogue.convertToDwarvish. Vietnamese marks are dropped first: the original only maps the
    /// plain alphabet, and the shifted marked letters have no glyph in the game's font.
    /// </summary>
    public static string ToDwarvish(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (char letter in text.Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(letter) == UnicodeCategory.NonSpacingMark) continue;
            string? mapped = letter switch
            {
                '\n' or 'n' or 'p' => "",
                ' ' or '!' or '"' or '\'' or ',' or '.' or '?' or 'h' or 'm' or 's' => letter.ToString(),
                '0' => "Q", '1' => "M", '5' => "X", '9' => "V",
                'A' => "O", 'E' => "U", 'I' => "E", 'O' => "A", 'U' => "I", 'Y' => "Ol", 'Z' => "B",
                'a' => "o", 'c' => "t", 'd' => "p", 'e' => "u", 'g' => "l", 'i' => "e", 'o' => "a",
                't' => "n", 'u' => "i", 'y' => "ol", 'z' => "b",
                _ => char.IsLetterOrDigit(letter) ? ((char)(letter + 2)).ToString() : ""
            };
            result.Append(mapped);
        }
        return result.Replace("nhu", "doo").ToString();
    }
}
