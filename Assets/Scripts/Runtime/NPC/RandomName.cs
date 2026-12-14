using System.Collections.Generic;
using System.Linq;

/// <summary>Dialogue.randomName (English branch): the dice button of NamingMenu.</summary>
internal static class RandomName
{
    private static readonly System.Random random = new();

    private static readonly string[] Starts =
    {
        "B", "Br", "J", "F", "S", "M", "C", "Ch", "L", "P", "K", "W", "G", "Z", "Tr", "T", "Gr", "Fr", "Pr",
        "N", "Sn", "R", "Sh", "St"
    };
    private static readonly string[] Middles = { "ll", "tch", "l", "m", "n", "p", "r", "s", "t", "c", "rt", "ts" };
    private static readonly string[] Vowels = { "a", "e", "i", "o", "u" };
    private static readonly string[] Endings = { "ie", "o", "a", "ers", "ley" };

    private static readonly Dictionary<char, string[]> LongEndings = new()
    {
        ['a'] = new[] { "nie", "bell", "bo", "boo", "bella", "s" },
        ['e'] = new[] { "ll", "llo", "", "o" },
        ['i'] = new[] { "ck", "e", "bo", "ba", "lo", "la", "to", "ta", "no", "na", "ni", "a", "o", "zor", "que", "ca", "co", "mi" },
        ['o'] = new[] { "nie", "ze", "dy", "da", "o", "ver", "la", "lo", "s", "ny", "mo", "ra" },
        ['u'] = new[] { "rt", "mo", "", "s" },
    };
    private static readonly Dictionary<char, string[]> ShortEndings = new()
    {
        ['a'] = new[] { "nny", "sper", "trina", "bo", "-bell", "boo", "lbert", "sko", "sh", "ck", "ishe", "rk" },
        ['e'] = new[] { "lla", "llo", "rnard", "cardo", "ffe", "ppo", "ppa", "tch", "x" },
        ['i'] = new[] { "llard", "lly", "lbo", "cky", "card", "ne", "nnie", "lbert", "nono", "nano", "nana", "ana", "nsy", "msy", "skers", "rdo", "rda", "sh" },
        ['o'] = new[] { "nie", "zzy", "do", "na", "la", "la", "ver", "ng", "ngus", "ny", "-mo", "llo", "ze", "ra", "ma", "cco", "z" },
        ['u'] = new[] { "ssie", "bbie", "ffy", "bba", "rt", "s", "mby", "mbo", "mbus", "ngus", "cky" },
    };
    private static readonly string[] Banned =
    {
        "sex", "taboo", "fuck", "rape", "cock", "willy", "cum", "goock", "trann", "gook", "bitch", "shit", "pusie",
        "kike", "nigg", "puss"
    };

    private static bool IsVowel(char c) => "aeiou".IndexOf(c) >= 0;

    internal static string Next()
    {
        int length = random.Next(3, 6);
        // The original's Next(Length - 1) never picks the last entry of a list; kept as is.
        string name = Starts[random.Next(Starts.Length - 1)];
        for (int i = 1; i < length - 1; i++)
        {
            name += i % 2 != 0 ? Vowels[random.Next(Vowels.Length)] : Middles[random.Next(Middles.Length)];
            if (name.Length >= length) break;
        }
        char last = name[^1];
        if (random.NextDouble() < 0.5 && !IsVowel(last))
            name += Endings[random.Next(Endings.Length)];
        else if (IsVowel(last))
        {
            if (random.NextDouble() < 0.8)
            {
                string[] options = name.Length <= 3 ? ShortEndings[last] : LongEndings[last];
                name += options[random.Next(options.Length - 1)];
            }
        }
        else
            name += Vowels[random.Next(Vowels.Length)];

        for (int i = name.Length - 1; i > 2; i--)
        {
            if (!IsVowel(name[i]) || !IsVowel(name[i - 2])) continue;
            switch (name[i - 1])
            {
                case 'c': name = name[..i] + "k" + name[i..]; i--; break;
                case 'l': name = name[..(i - 1)] + "n" + name[i..]; i--; break;
                case 'r': name = name[..(i - 1)] + "k" + name[i..]; i--; break;
            }
        }
        if (name.Length <= 3 && random.NextDouble() < 0.1)
            name = random.NextDouble() < 0.5 ? name + name : name + "-" + name;
        if (name.Length <= 2 && name[^1] == 'e')
            name += random.NextDouble() < 0.3 ? "m" : random.NextDouble() < 0.5 ? "p" : "b";
        string lower = name.ToLowerInvariant();
        if (Banned.Any(lower.Contains)) name = random.NextDouble() < 0.5 ? "Bobo" : "Wumbus";
        return name;
    }
}
