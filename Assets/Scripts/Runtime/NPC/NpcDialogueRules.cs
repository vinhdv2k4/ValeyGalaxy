#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

// Plain C#: the game and the backend (GameBackend.csproj) compile the same file.
namespace NpcDialogues
{
    /// <summary>What NPC.cs and Dialogue.cs ask the day and the farmer's save for.</summary>
    internal sealed class DialogueFacts
    {
        private static readonly string[] Seasons = { "spring", "summer", "fall", "winter" };
        private static readonly string[] SeasonWords = { "mùa xuân", "mùa hè", "mùa thu", "mùa đông" };
        private static readonly string[] Weekdays = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };

        /// <summary>Stats.DaysPlayed: 1 is spring 1 of year 1.</summary>
        internal int AbsoluteDay = 1;
        internal bool Raining, CommunityCenterOpen, BusRepaired;
        internal bool Male = true;
        internal string Farmer = "farmer", Farm = "", Favorite = "", Pet = "";
        /// <summary>Farmer.dialogueQuestionsAnswered.</summary>
        internal Func<int, bool> Answered = _ => false;
        /// <summary>Farmer.mailReceived: the "$1" ids, the topics heard ("Abigail_Introduction") and "pamHouseUpgrade".</summary>
        internal Func<string, bool> Mail = _ => false;
        /// <summary>Farmer.activeDialogueEvents, in the order they began.</summary>
        internal IReadOnlyList<string> Topics = Array.Empty<string>();
        internal Random Random = new Random();
        internal Func<string> RandomName = () => "Bobo";
        internal Func<string> Time = () => "";

        internal int DayOfMonth => (AbsoluteDay - 1) % 28 + 1;
        internal int Year => (AbsoluteDay - 1) / 112 + 1;
        internal string Season => Seasons[(AbsoluteDay - 1) / 28 % 4];
        internal string SeasonWord => SeasonWords[(AbsoluteDay - 1) / 28 % 4];
        internal string Weekday => Weekdays[(AbsoluteDay - 1) % 7];
    }

    /// <summary>Which of a villager's lines is said: the keys of Characters/Dialogue/&lt;name&gt;.</summary>
    internal static class DialogueKeys
    {
        /// <summary>The key a line from Characters/Dialogue/rainy goes by.</summary>
        internal const string Rainy = "rainy";
        private static readonly int[] HeartSteps = { 10, 8, 6, 4, 2 };

        /// <summary>
        /// NPC.loadCurrentDialogue: the line of the day, or null when there is none. The rain roll is of the day
        /// and the villager's home, so a save opened again in the same day finds the same line.
        /// </summary>
        internal static string ForDay(string npc, IReadOnlyDictionary<string, string> lines, bool hasRainyLine,
            DialogueFacts facts, int hearts, int homeX, int homeY, int farmSeed)
        {
            var random = new Random(unchecked(facts.AbsoluteDay * 77 + farmSeed / 2 + 2 + homeX * 64 * 77 + homeY * 64 * 777));
            // The first roll is for "I heard that ... likes ...", which needs Data/NPCDispositions.
            random.NextDouble();
            if (facts.Raining && random.NextDouble() < 0.5 && hasRainyLine && RainCounts(npc, facts)) return Rainy;
            return Retrieve(npc, lines, facts, facts.Season + "_", hearts) ?? Retrieve(npc, lines, facts, "", hearts);
        }

        private static bool RainCounts(string npc, DialogueFacts facts) =>
            !(npc == "Krobus" && facts.Weekday == "Fri") && !(npc == "Penny" && facts.Mail("pamHouseUpgrade"));

        /// <summary>NPC.tryToRetrieveDialogue without a spouse.</summary>
        internal static string Retrieve(string npc, IReadOnlyDictionary<string, string> lines, DialogueFacts facts,
            string preface, int hearts)
        {
            int year = Math.Min(facts.Year, 2);
            string weekday = facts.Weekday, date = facts.DayOfMonth.ToString(CultureInfo.InvariantCulture);
            if (npc == "Pierre" && facts.CommunityCenterOpen && weekday == "Wed") weekday = "Sat";
            if (year == 1 && lines.ContainsKey(preface + date)) return preface + date;
            if (lines.ContainsKey(preface + date + "_" + year)) return preface + date + "_" + year;
            // The data is 1.6's: "4_*" is the 4th of any year.
            if (lines.ContainsKey(preface + date + "_*")) return preface + date + "_*";
            foreach (int step in HeartSteps)
            {
                string key = preface + weekday + step;
                if (hearts < step || !lines.ContainsKey(key)) continue;
                if (key == "fall_Mon4" && npc == "Penny" && facts.Mail("pamHouseUpgrade")) key = "fall_Mon";
                return lines.ContainsKey(key + "_" + year) ? key + "_" + year : key;
            }
            string day = preface + weekday;
            if (!lines.ContainsKey(day)) return null;
            if (npc == "Caroline" && facts.CommunityCenterOpen && day == "summer_Mon") return "summer_Wed";
            return lines.ContainsKey(day + "_" + year) ? day + "_" + year : day;
        }

        /// <summary>NPC.checkForNewCurrentDialogue: news the villager has something to say about and has not yet.</summary>
        internal static string ForTopic(string npc, IReadOnlyDictionary<string, string> lines, DialogueFacts facts)
        {
            foreach (string topic in facts.Topics)
                if (topic.Length > 0 && lines.ContainsKey(topic) && !facts.Mail(npc + "_" + topic)) return topic;
            return null;
        }

        /// <summary>
        /// NPC.checkForNewCurrentDialogue: a line for the place. The season goes before the map without an
        /// underscore, as the original writes it, so keys like "summer_Town_57_40" are never found there either.
        /// </summary>
        internal static string ForPlace(IReadOnlyDictionary<string, string> lines, DialogueFacts facts, string map,
            int tileX, int tileY, int hearts)
        {
            if (string.IsNullOrEmpty(map)) return null;
            string season = facts.Season == "spring" ? "" : facts.Season;
            return Place(season + map) ?? (season.Length > 0 ? Place(map) : null);

            string Place(string place)
            {
                string key = place + "_" + tileX + "_" + tileY;
                if (lines.ContainsKey(key)) return key;
                key = place + "_" + facts.Weekday;
                if (lines.ContainsKey(key)) return key;
                foreach (int step in HeartSteps)
                    if (hearts >= step && lines.ContainsKey(place + step)) return place + step;
                return lines.ContainsKey(place) ? place : null;
            }
        }

        private static readonly Regex Question = new Regex(@"\$q [^#]* ([^\s#]+)(?=#|$)", RegexOptions.Compiled);
        private static readonly Regex Response = new Regex(@"\$r (-?\d+) (-?\d+) ([^\s#]+)(?=#)", RegexOptions.Compiled);

        /// <summary>
        /// Whether the villager can have said <paramref name="wanted"/> today, with any friendship up to
        /// <paramref name="hearts"/>: the server's check before a line counts. Without a map no line for a place counts.
        /// </summary>
        internal static bool CanBeSaid(string npc, IReadOnlyDictionary<string, string> lines, DialogueFacts facts,
            string map, int hearts, string wanted)
        {
            if (wanted == null || !lines.ContainsKey(wanted)) return false;
            var reached = new HashSet<string>(StringComparer.Ordinal);
            var open = new Queue<string>();
            void Reach(string key)
            {
                if (key != null && lines.ContainsKey(key) && reached.Add(key)) open.Enqueue(key);
            }
            for (int step = 0; step <= Math.Max(0, hearts); step++)
                Reach(Retrieve(npc, lines, facts, facts.Season + "_", step) ?? Retrieve(npc, lines, facts, "", step));
            foreach (string topic in facts.Topics) Reach(topic);
            foreach (string key in lines.Keys)
                if (IsOfPlace(key, facts, map, hearts)) Reach(key);
            while (open.Count > 0)
            {
                string raw = lines[open.Dequeue()];
                foreach (Match match in Question.Matches(raw)) Reach(match.Groups[1].Value);
                foreach (Match match in Response.Matches(raw)) Reach(match.Groups[3].Value);
            }
            return reached.Contains(wanted);
        }

        private static bool IsOfPlace(string key, DialogueFacts facts, string map, int hearts)
        {
            if (string.IsNullOrEmpty(map)) return false;
            foreach (string place in new[] { map, facts.Season + map })
            {
                if (!key.StartsWith(place, StringComparison.Ordinal)) continue;
                string rest = key.Substring(place.Length);
                if (rest.Length == 0 || rest == "_" + facts.Weekday || Regex.IsMatch(rest, @"^_\d+_\d+$") ||
                    int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out int step) && step <= hearts) return true;
            }
            return false;
        }

        /// <summary>The "$r id friendship key" answers of a line, as they stand in the data.</summary>
        internal static List<DialogueResponse> ResponsesIn(string raw)
        {
            var found = new List<DialogueResponse>();
            foreach (Match match in Response.Matches(raw ?? ""))
                if (int.TryParse(match.Groups[1].Value, out int id) && int.TryParse(match.Groups[2].Value, out int friendship))
                    found.Add(new DialogueResponse(id, friendship, match.Groups[3].Value, "", null));
            return found;
        }

        /// <summary>The ids of "$q 19/20 key": with one of them answered the question is not asked again.</summary>
        internal static List<int> QuestionIdsIn(string raw)
        {
            var found = new List<int>();
            foreach (Match match in Regex.Matches(raw ?? "", @"\$q (-?\d+(?:/-?\d+)*) "))
                foreach (string id in match.Groups[1].Value.Split('/')) found.Add(int.Parse(id, CultureInfo.InvariantCulture));
            return found;
        }

        /// <summary>The "$1 id" of a line, or null.</summary>
        internal static string OnceIdIn(string raw)
        {
            Match match = Regex.Match(raw ?? "", @"(?:^|#)\$1 ([^ #]+)");
            return match.Success ? match.Groups[1].Value : null;
        }

        /// <summary>The object indices of a "[184 186]" in a line; empty when it gives nothing.</summary>
        internal static int[] ItemsIn(string raw)
        {
            Match match = Regex.Match(raw ?? "", @"\[(\d+(?: \d+)*)\]");
            return match.Success ? Array.ConvertAll(match.Groups[1].Value.Split(' '), int.Parse) : Array.Empty<int>();
        }

        internal static readonly Regex Reveal = new Regex(@"%revealtaste:([^#%:]+):(\d+)", RegexOptions.Compiled);

        /// <summary>Utility.ParseGiftReveals: whose taste a line gives away, and the object.</summary>
        internal static List<(string Npc, int Item)> RevealsIn(string raw)
        {
            var reveals = new List<(string, int)>();
            foreach (Match match in Reveal.Matches(raw ?? "")) reveals.Add((match.Groups[1].Value, int.Parse(match.Groups[2].Value)));
            return reveals;
        }
    }

    /// <summary>NPCDialogueResponse.</summary>
    internal sealed class DialogueResponse
    {
        internal readonly int Id, Friendship;
        internal readonly string Key, Text;
        /// <summary>The key of the line the question stands in: the server looks the answer up there.</summary>
        internal readonly string Origin;

        internal DialogueResponse(int id, int friendship, string key, string text, string origin)
        {
            Id = id;
            Friendship = friendship;
            Key = key;
            Text = text;
            Origin = origin;
        }
    }

    /// <summary>One screen of a dialogue box and what reading it does.</summary>
    internal readonly struct DialogueScreen
    {
        internal readonly string Text;
        internal readonly int Portrait;
        /// <summary>A "%" line tells what happens: nobody speaks, so there is no portrait.</summary>
        internal readonly bool Narration;
        /// <summary>The key of the line, for the server; null for a text that is not from the villager's file.</summary>
        internal readonly string Key;
        /// <summary>"$1": from now on the farmer has heard this.</summary>
        internal readonly string OnceId;
        /// <summary>"[184]": the villager hands something over.</summary>
        internal readonly bool GivesItem;
        /// <summary>"%revealtaste": the gift log fills in what somebody thinks of a present.</summary>
        internal readonly bool RevealsTaste;

        internal DialogueScreen(string text, int portrait, bool narration, string key, string onceId, bool givesItem, bool revealsTaste = false)
        {
            Text = text;
            Portrait = portrait;
            Narration = narration;
            Key = key;
            OnceId = onceId;
            GivesItem = givesItem;
            RevealsTaste = revealsTaste;
        }
    }

    /// <summary>Dialogue.cs: one dialogue, its strings and where the conversation has got to.</summary>
    internal sealed class DialogueText
    {
        private sealed class Part
        {
            internal string Text, Key;
        }

        private readonly DialogueFacts facts;
        private readonly IReadOnlyDictionary<string, string> lines;
        private readonly List<Part> parts = new List<Part>();
        private readonly List<DialogueResponse> responses = new List<DialogueResponse>();
        private readonly List<string> quickResponses = new List<string>();
        private bool interactive, quick, continued;
        /// <summary>A "$y" question: its reply takes the place of all there was to say.</summary>
        internal bool IsQuick => quick;
        private int index, portrait;

        internal bool Finished { get; private set; }
        /// <summary>A line about the place: forgotten when the villager walks on.</summary>
        internal bool RemoveOnNextMove { get; set; }
        internal int Count => parts.Count;
        internal IReadOnlyList<DialogueResponse> Responses => responses;
        /// <summary>Dialogue.isCurrentDialogueAQuestion.</summary>
        internal bool IsQuestion => interactive && responses.Count > 0 && index == parts.Count - 1;

        /// <param name="lines">The villager's lines, for the questions that lead to another one; may be null.</param>
        /// <param name="key">The key of <paramref name="raw"/> among them; null for any other text.</param>
        internal DialogueText(string raw, string key, IReadOnlyDictionary<string, string> lines, DialogueFacts facts)
        {
            this.facts = facts;
            this.lines = lines;
            Parse(raw, key);
            CheckAttributes();
        }

        private void Add(string text, string key) => parts.Add(new Part { Text = text, Key = key });

        private void ContinueLast()
        {
            if (parts.Count > 0) parts[parts.Count - 1].Text += "{";
        }

        /// <summary>Dialogue.parseDialogueString.</summary>
        private void Parse(string master, string key)
        {
            responses.Clear();
            string[] source = Tidy(master ?? "...").Split('#');
            for (int at = 0; at < source.Length; at++)
            {
                if (source[at].Length < 2) continue;
                source[at] = Special(source[at]);
                string[] words = source[at].Split(' ');
                bool more = at + 1 < source.Length;
                switch (source[at].Length < 2 ? "" : source[at].Substring(0, 2))
                {
                    case "$e":
                    case "$k": // dialogueToBeKilled is set and never read.
                        break;
                    case "$b":
                        ContinueLast();
                        break;
                    case "$1" when words.Length > 1:
                        if (!facts.Mail(words[1]))
                        {
                            if (more) Add(words[1] + "}" + Special(source[at + 1]), key);
                            return;
                        }
                        at += 3;
                        if (at < source.Length) Add(Special(source[at]), key);
                        break;
                    case "$c" when words.Length > 1:
                        if (!double.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double chance)) chance = 1;
                        if (facts.Random.NextDouble() > chance) at++;
                        else
                        {
                            if (more) Add(Special(source[at + 1]), key);
                            at += 3;
                        }
                        break;
                    case "$q" when words[0] == "$query":
                        // 1.6's data asks for a wedding this way: nobody is married here, so the other half is said.
                        source = Half(source, at, false);
                        at = -1;
                        break;
                    case "$q" when words.Length > 1:
                        ContinueLast();
                        string[] ids = words[1].Split('/');
                        bool answered = false;
                        foreach (string id in ids) answered |= facts.Answered(Number(id));
                        if (!answered || Number(ids[0]) == -1) interactive = true;
                        else if (words.Length > 2 && lines != null && lines.TryGetValue(words[2], out string other))
                        {
                            source = Tidy(other).Split('#');
                            key = words[2];
                            at = -1;
                        }
                        break;
                    case "$r" when words.Length > 3:
                        interactive = true;
                        responses.Add(new DialogueResponse(Number(words[1]), Number(words[2]), words[3],
                            more ? Special(source[at + 1]) : "", key));
                        at++;
                        break;
                    case "$p" when words.Length > 1 && more:
                        // Only the first id is looked at, however many there are.
                        string[] halves = source[at + 1].Split('|');
                        if (facts.Answered(Number(words[1])))
                        {
                            source = new[] { halves[0] };
                            at = -1;
                        }
                        else source[at + 1] = halves[halves.Length - 1];
                        break;
                    case "$d" when words.Length > 1:
                        source = Half(source, at, IsTrue(words[1].ToLowerInvariant()));
                        at = -1;
                        break;
                    case "$y":
                        ParseQuick(source[at], key);
                        break;
                    default:
                        Add(Gender(source[at], '^'), key);
                        break;
                }
            }
        }

        /// <summary>"$d what#when so|otherwise"; without a "|" each half is a single string.</summary>
        private static string[] Half(string[] source, int at, bool first)
        {
            string rest = string.Join("#", source, at + 1, source.Length - at - 1);
            string[] halves = rest.Split(rest.IndexOf('|') >= 0 ? '|' : '#');
            return (first || halves.Length < 2 ? halves[0] : halves[1]).Split('#');
        }

        private bool IsTrue(string state) => state switch
        {
            "joja" => !facts.CommunityCenterOpen,
            "cc" or "communitycenter" => facts.CommunityCenterOpen,
            "bus" => facts.BusRepaired,
            "kent" => facts.Year >= 2,
            _ => false
        };

        /// <summary>"$y 'question_answer_reply_answer_reply'": small talk that changes nothing.</summary>
        private void ParseQuick(string text, string key)
        {
            quick = interactive = true;
            string body = text.Substring(text.IndexOf('\'') + 1);
            int close = body.LastIndexOf('\'');
            string[] pieces = (close < 0 ? body : body.Substring(0, close)).Split('_');
            Add(pieces[0], key);
            for (int i = 1; i + 1 < pieces.Length; i += 2)
            {
                responses.Add(new DialogueResponse(-1, 0, "quickResponse" + i, pieces[i], null));
                quickResponses.Add(pieces[i + 1].Replace("*", "#$b#"));
            }
        }

        private static int Number(string text) =>
            int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) ? number : -1;

        private string Gender(string text, char split)
        {
            int at = text.IndexOf(split);
            return at < 0 ? text : facts.Male ? text.Substring(0, at) : text.Substring(at + 1);
        }

        private static readonly Regex GenderWords = new Regex(@"\$\{([^}^¦]*)[\^¦]([^}^¦]*)(?:[\^¦][^}]*)?\}\$?", RegexOptions.Compiled);

        /// <summary>What 1.6's data adds to the language, and the marks that show nothing here.</summary>
        private string Tidy(string master)
        {
            // "one||another": one a week, in turn.
            if (master.IndexOf("||", StringComparison.Ordinal) >= 0)
            {
                string[] weeks = master.Split(new[] { "||" }, StringSplitOptions.None);
                master = weeks[facts.AbsoluteDay / 7 % weeks.Length];
            }
            if (master.IndexOf("${", StringComparison.Ordinal) >= 0)
                master = GenderWords.Replace(master, match => match.Groups[facts.Male ? 1 : 2].Value);
            if (master.IndexOf('%') < 0) return master;
            return master.Replace("%noturn", "").Replace("%season", facts.SeasonWord);
        }

        /// <summary>Dialogue.checkForSpecialCharacters.</summary>
        private string Special(string text)
        {
            text = text.Replace("@", facts.Farmer);
            if (text.IndexOf('%') >= 0)
            {
                string Pick(string[] words) => words[facts.Random.Next(words.Length)];
                text = text.Replace("%adj", Pick(DialogueWords.Adjectives));
                // The first noun and the others are different words.
                int noun = text.IndexOf("%noun", StringComparison.Ordinal);
                if (noun >= 0)
                    text = text.Substring(0, noun) + Pick(DialogueWords.Nouns) +
                        text.Substring(noun + 5).Replace("%noun", Pick(DialogueWords.Nouns));
                // "%spouse" is only in lines for the married: there is nobody to name, here as there.
                text = text.Replace("%place", Pick(DialogueWords.Places)).Replace("%name", facts.RandomName())
                    .Replace("%firstnameletter", facts.Farmer.Substring(0, facts.Farmer.Length / 2))
                    .Replace("%band", "The Alfalfas").Replace("%book", Book)
                    .Replace("%farm", facts.Farm).Replace("%favorite", facts.Favorite)
                    .Replace("%year", facts.Year.ToString(CultureInfo.InvariantCulture))
                    .Replace("%kid1", "đứa lớn").Replace("%kid2", "đứa nhỏ").Replace("%pet", facts.Pet)
                    .Replace("%fork", "").Replace("%rival", facts.RandomName());
            }
            return Gender(text, '¦');
        }

        /// <summary>Game1.elliottBookName: the kind of book the farmer told him to write.</summary>
        private string Book => facts.Answered(958699) ? "The Blue Tower"
            : facts.Answered(958700) ? "Camellia Station" : "The Rise and Fall of Planet Yazzo";

        private static readonly string[] Emotions = { "$h", "$s", "$u", "$l", "$a" };

        /// <summary>Dialogue.checkForSpecialDialogueAttributes and checkEmotions, for the string now said.</summary>
        private void CheckAttributes()
        {
            portrait = 0;
            continued = false;
            if (index >= parts.Count) return;
            Part part = parts[index];
            if (part.Text.IndexOf('{') >= 0)
            {
                part.Text = part.Text.Replace("{", "");
                continued = true;
            }
            for (int i = 0; i < Emotions.Length; i++)
                if (part.Text.IndexOf(Emotions[i], StringComparison.Ordinal) >= 0)
                {
                    part.Text = part.Text.Replace(Emotions[i], "");
                    portrait = i + 1;
                    return;
                }
            int at = part.Text.IndexOf('$');
            if (at < 0) return;
            int length = at + 2 < part.Text.Length && char.IsDigit(part.Text[at + 2]) ? 3 : Math.Min(2, part.Text.Length - at);
            string emotion = part.Text.Substring(at, length);
            part.Text = part.Text.Replace(emotion, "");
            if (int.TryParse(emotion.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out int number)) portrait = number;
        }

        /// <summary>Dialogue.getCurrentDialogue.</summary>
        internal DialogueScreen Read()
        {
            if (index >= parts.Count || Finished) return new DialogueScreen("", 0, false, null, null, false);
            Part part = parts[index];
            string once = null;
            int mark = part.Text.IndexOf('}');
            if (mark >= 0)
            {
                once = part.Text.Substring(0, mark);
                part.Text = part.Text.Substring(mark + 1).Replace("$k", "");
            }
            bool reveals = DialogueKeys.Reveal.IsMatch(part.Text);
            if (reveals) part.Text = DialogueKeys.Reveal.Replace(part.Text, "");
            bool item = false;
            int open = part.Text.IndexOf('['), close = part.Text.IndexOf(']');
            if (open >= 0 && close > open)
            {
                item = DialogueKeys.ItemsIn(part.Text).Length > 0;
                part.Text = part.Text.Remove(open, close - open + 1);
            }
            if (part.Text.IndexOf("$k", StringComparison.Ordinal) >= 0)
            {
                part.Text = part.Text.Replace("$k", "");
                parts.RemoveRange(index + 1, parts.Count - 1 - index);
                Finished = true;
            }
            bool narration = part.Text.Length > 1 && part.Text[0] == '%';
            string text = narration ? part.Text.Substring(1) : part.Text.Replace("%time", facts.Time());
            return new DialogueScreen(text.Trim(), portrait, narration, part.Key, once, item, reveals);
        }

        /// <summary>Dialogue.exitCurrentDialogue: true when the next string follows in the same box ("$b").</summary>
        internal bool Next()
        {
            if (Finished || index >= parts.Count - 1)
            {
                Finished = true;
                return false;
            }
            bool same = continued;
            index++;
            CheckAttributes();
            return same;
        }

        /// <summary>
        /// Dialogue.chooseResponse: the answer's line follows in the same box. Returns the text of a quick
        /// response instead, which takes the place of everything the villager had to say.
        /// </summary>
        internal string Choose(int choice)
        {
            interactive = false;
            if (quick)
            {
                Finished = true;
                return quickResponses[choice];
            }
            // Found by its key: of two answers with the same reply the first counts.
            DialogueResponse response = responses.Find(other => other.Key == responses[choice].Key);
            int before = parts.Count;
            if (lines != null && lines.TryGetValue(response.Key, out string raw)) Parse(raw, response.Key);
            Finished = parts.Count == before;
            if (Finished) return null;
            index++;
            CheckAttributes();
            return null;
        }
    }

    /// <summary>NPC.CurrentDialogue: what a villager still has to say today, the newest on top.</summary>
    internal sealed class DialogueStack
    {
        private readonly List<DialogueText> texts = new List<DialogueText>();

        internal DialogueText Top => texts.Count == 0 ? null : texts[texts.Count - 1];
        internal int Count => texts.Count;

        internal void Push(DialogueText text) => texts.Add(text);
        internal void Clear() => texts.Clear();
        internal void Remove(DialogueText text) => texts.Remove(text);

        /// <summary>The villager walked on: what was about this place is not said any more.</summary>
        internal void Moved()
        {
            while (Top != null && Top.RemoveOnNextMove) texts.RemoveAt(texts.Count - 1);
        }
    }

    /// <summary>The words of the villagers' dreams and stories (Dialogue.adjectives, nouns and places).</summary>
    internal static class DialogueWords
    {
        internal static readonly string[] Adjectives =
        {
            "tím", "nhớp nháp", "bám đầy phấn", "xanh lá", "mềm mịn", "mập mạp", "khổng lồ", "béo ngậy", "ảm đạm", "thực dụng",
            "lêu nghêu", "ngờ nghệch", "cứng giòn", "tuyệt vời", "dai như cao su", "ngớ ngẩn", "can đảm", "biết điều", "cô đơn", "cay đắng"
        };
        internal static readonly string[] Nouns =
        {
            "con rồng", "bữa tiệc buffet", "cái bánh quy", "con robot", "hành tinh", "quả ớt", "ngôi mộ", "con linh cẩu",
            "đôi môi", "con chim cút", "miếng phô mai", "thảm họa", "chiếc áo mưa", "chiếc giày", "tòa lâu đài", "yêu tinh",
            "cái máy bơm", "miếng khoai chiên", "bộ tóc giả", "nàng tiên cá", "cái đùi gà", "con rối", "chiếc tàu ngầm"
        };
        internal static readonly string[] Places =
        {
            "Castle Village", "Basket Town", "Pine Mesa City", "Point Drake", "Minister Valley", "Grampleton", "Zuzu City",
            "một hòn đảo nhỏ ngoài khơi", "Fort Josa", "Chestervale", "Fern Islands", "Tanker Grove"
        };

        /// <summary>
        /// Dialogue.convertToDwarvish. Vietnamese marks are dropped first: the original only maps the plain
        /// alphabet, and the shifted marked letters have no glyph in the game's font.
        /// </summary>
        internal static string ToDwarvish(string text)
        {
            var result = new StringBuilder(text.Length);
            foreach (char letter in text.Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(letter) == UnicodeCategory.NonSpacingMark) continue;
                result.Append(letter switch
                {
                    '\n' or 'n' or 'p' => "",
                    ' ' or '!' or '"' or '\'' or ',' or '.' or '?' or 'h' or 'm' or 's' => letter.ToString(),
                    '0' => "Q", '1' => "M", '5' => "X", '9' => "V",
                    'A' => "O", 'E' => "U", 'I' => "E", 'O' => "A", 'U' => "I", 'Y' => "Ol", 'Z' => "B",
                    'a' => "o", 'c' => "t", 'd' => "p", 'e' => "u", 'g' => "l", 'i' => "e", 'o' => "a",
                    't' => "n", 'u' => "i", 'y' => "ol", 'z' => "b",
                    _ => char.IsLetterOrDigit(letter) ? ((char)(letter + 2)).ToString() : ""
                });
            }
            return result.Replace("nhu", "doo").ToString();
        }
    }
}
