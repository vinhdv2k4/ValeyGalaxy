using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using NpcDialogues;
using NpcSchedules;
using UnityEngine;

/// <summary>
/// What the villagers have to say today (NPC.CurrentDialogue) and the talk itself (NPC.checkAction): news first,
/// then lines for the place, then the line of the day. "$b" goes on in the same box, "$e" ends it and the next
/// talk goes on from there; whoever has said everything says nothing more until tomorrow.
/// The rules are in NpcDialogueRules.cs, which the server shares.
/// </summary>
internal static class NpcTalk
{
    private static readonly Dictionary<string, DialogueStack> Stacks = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> Files = new(StringComparer.Ordinal);
    private static readonly System.Random Random = new();
    // Sent to the server and not in a snapshot yet.
    private static readonly HashSet<string> Heard = new(StringComparer.Ordinal);
    private static readonly HashSet<int> Answered = new();
    private static string loadedFarmer;
    private static int loadedDay = -1;

    // NPC.getHitByPlayer (NPC.cs.4293 and 4294).
    private static readonly string[] HitLines = { "Ái! Bạn làm cái trò gì vậy?$a", "Đau quá... Sao bạn lại làm thế?$s" };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        Stacks.Clear();
        Files.Clear();
        Heard.Clear();
        Answered.Clear();
        loadedFarmer = null;
        loadedDay = -1;
    }

    /// <summary>Speaking to a villager; false when there is nothing (more) to say today.</summary>
    internal static bool Talk(NpcActor actor, OnlineGameState online) =>
        Talk(actor.DisplayName, actor, actor.TalkMap, actor.Tile, online);

    /// <summary>Speaking to Krobus or the Dwarf, who stand at their shops.</summary>
    internal static bool TalkToResident(string npc, OnlineGameState online) =>
        NpcHome.All.TryGetValue(npc, out NpcHome home) && Talk(npc, null, home.Map, new Vector2Int(home.Tile.X, home.Tile.Y), online);

    private static bool Talk(string npc, NpcActor actor, string map, Vector2Int tile, OnlineGameState online)
    {
        if (LinesOf(npc) == null) return false;
        DialogueStack stack = StackOf(npc, online);
        // "FullCrabPond" is news too: it takes the place of the day's line.
        List<NpcDialoguePage> crabs = FishPondView.WillyCrabPages(npc, online);
        if (crabs != null)
        {
            stack.Clear();
            Open(npc, actor, crabs);
            if (online != null) online.RecordTalk(npc);
            return true;
        }
        if (FindNews(npc, map, tile, online, out string key, out bool topic))
        {
            if (topic)
            {
                stack.Clear();
                if (key.IndexOf("dumped", StringComparison.Ordinal) < 0 && Heard.Add(npc + "_" + key) && online != null)
                    online.HearNpcLine(npc, key);
            }
            stack.Push(new DialogueText(LinesOf(npc)[key], key, LinesOf(npc), Facts(online)) { RemoveOnNextMove = !topic });
        }
        if (!ShowNext(npc, actor, stack, online)) return false;
        // NPC.grantConversationFriendship, once a day.
        if (online != null) online.RecordTalk(npc);
        return true;
    }

    /// <summary>
    /// NPC.setTemporaryMessages with "silent": one who plays the flute or the cards takes no notice of the
    /// farmer, nor of a present, unless there is news.
    /// </summary>
    internal static bool IsSilentTo(NpcActor actor, OnlineGameState online) =>
        actor.IsSilent && !FindNews(actor.DisplayName, actor.TalkMap, actor.Tile, online, out _, out _);

    /// <summary>NPC.checkForNewCurrentDialogue.</summary>
    private static bool FindNews(string npc, string map, Vector2Int tile, OnlineGameState online, out string key, out bool topic)
    {
        key = null;
        topic = false;
        var lines = LinesOf(npc);
        if (lines == null) return false;
        DialogueFacts facts = Facts(online);
        key = DialogueKeys.ForTopic(npc, lines, facts);
        topic = key != null;
        key ??= DialogueKeys.ForPlace(lines, facts, map, tile.x, tile.y, Hearts(npc, online));
        return key != null;
    }

    /// <summary>Game1.drawDialogue(npc, text): said at once, and what is left of it the next time.</summary>
    internal static void Say(string npc, NpcActor actor, string text, OnlineGameState online = null)
    {
        if (string.IsNullOrWhiteSpace(text)) text = "...";
        DialogueStack stack = StackOf(npc, online);
        stack.Push(new DialogueText(text, null, LinesOf(npc), Facts(online)));
        ShowNext(npc, actor, stack, online);
    }

    /// <summary>
    /// Event.checkAction: the villager's own line for the festival, or else what they had to say that day.
    /// Nothing more once it is all said.
    /// </summary>
    internal static void TalkAtFestival(string festival, string npc, string line, OnlineGameState online)
    {
        DialogueStack stack;
        if (line == null)
        {
            if (LinesOf(npc) == null) return;
            stack = StackOf(npc, online);
        }
        else
        {
            CheckDay(online);
            string actor = festival + "/" + npc;
            if (!Stacks.TryGetValue(actor, out stack))
            {
                Stacks[actor] = stack = new DialogueStack();
                stack.Push(new DialogueText(line, null, LinesOf(npc), Facts(online)));
            }
        }
        if (ShowNext(npc, null, stack, online) && online != null) online.RecordTalk(npc);
    }

    /// <summary>NPC.CurrentDialogue.Count > 0 at a festival: the villager still has something to say there.</summary>
    internal static bool HasFestivalLine(string festival, string npc, string line, OnlineGameState online)
    {
        if (line == null) return LinesOf(npc) != null && StackOf(npc, online).Top != null;
        CheckDay(online);
        return !Stacks.TryGetValue(festival + "/" + npc, out DialogueStack stack) || stack.Top != null;
    }

    /// <summary>NPC.setNewDialogue during a festival: this in place of whatever was left to say.</summary>
    internal static void SetFestivalLine(string festival, string npc, string text, OnlineGameState online)
    {
        CheckDay(online);
        var stack = new DialogueStack();
        if (text != null) stack.Push(new DialogueText(text, null, LinesOf(npc), Facts(online)));
        Stacks[festival + "/" + npc] = stack;
    }

    /// <summary>NPC.setNewDialogue: this in place of what the villager had to say that day.</summary>
    internal static void SetNews(string npc, string text, OnlineGameState online)
    {
        DialogueStack stack = StackOf(npc, online);
        stack.Clear();
        stack.Push(new DialogueText(text, null, LinesOf(npc), Facts(online)));
    }

    /// <summary>Speaking to one who has lines but no friendship (Mister Qi).</summary>
    internal static bool TalkToStranger(string npc, OnlineGameState online) =>
        LinesOf(npc) != null && ShowNext(npc, null, StackOf(npc, online), online);

    /// <summary>NPC.getHitByPlayer: the next thing this villager says is about the shot.</summary>
    internal static void Hit(string npc, OnlineGameState online)
    {
        DialogueStack stack = StackOf(npc, online);
        stack.Clear();
        stack.Push(new DialogueText(HitLines[Random.Next(HitLines.Length)], null, null, Facts(online)));
    }

    /// <summary>The villager starts to walk: lines about the place are over.</summary>
    internal static void Moved(string npc)
    {
        if (Stacks.TryGetValue(npc, out DialogueStack stack)) stack.Moved();
    }

    // ── The box ──────────────────────────────────────────────────────────────────────────────

    private static bool ShowNext(string npc, NpcActor actor, DialogueStack stack, OnlineGameState online)
    {
        DialogueText text = stack.Top;
        if (text == null) return false;
        var pages = new List<NpcDialoguePage>();
        while (true)
        {
            bool asks = text.IsQuestion;
            DialogueScreen screen = text.Read();
            string said = Voice(npc, screen, online);
            Report(npc, screen, online);
            // A question comes in the same box, after what leads up to it.
            if (asks) pages.Add(new NpcDialoguePage(said, screen.Portrait, screen.Narration, Answers(npc, actor, stack, text, online), text.IsQuick));
            else if (said.Length > 0) pages.Add(new NpcDialoguePage(said, screen.Portrait, screen.Narration));
            if (asks || !text.Next()) break;
        }
        if (text.Finished) stack.Remove(text);
        if (pages.Count == 0) return false;
        Open(npc, actor, pages);
        return true;
    }

    private static void Open(string npc, NpcActor actor, List<NpcDialoguePage> pages)
    {
        if (actor != null) NpcConversation.ShowVillager(actor, pages);
        else NpcConversation.ShowPages(npc, pages);
    }

    private static List<(string Label, Action Choose)> Answers(string npc, NpcActor actor, DialogueStack stack, DialogueText text, OnlineGameState online)
    {
        var options = new List<(string Label, Action Choose)>();
        for (int i = 0; i < text.Responses.Count; i++)
        {
            int choice = i;
            DialogueResponse response = text.Responses[i];
            options.Add((response.Text, () =>
            {
                string reply = text.Choose(choice);
                if (reply != null)
                {
                    // NPC.setNewDialogue: the reply takes the place of all there was to say.
                    stack.Clear();
                    stack.Push(new DialogueText(reply, null, LinesOf(npc), Facts(online)));
                }
                else if (response.Origin != null)
                {
                    if (response.Id != -1) Answered.Add(response.Id);
                    if (online != null) online.AnswerNpc(npc, response.Origin, choice);
                }
                ShowNext(npc, actor, stack, online);
            }));
        }
        return options;
    }

    /// <summary>Dialogue.convertToDwarvish for the Dwarf's own lines, until the farmer understands them.</summary>
    private static string Voice(string npc, DialogueScreen screen, OnlineGameState online) =>
        npc == "Dwarf" && screen.Key != null && !HasSeen(online, "canUnderstandDwarves")
            ? DialogueWords.ToDwarvish(screen.Text) : screen.Text;

    private static void Report(string npc, DialogueScreen screen, OnlineGameState online)
    {
        if (screen.Key == null || screen.Key == DialogueKeys.Rainy || screen.OnceId == null && !screen.GivesItem && !screen.RevealsTaste) return;
        if (screen.OnceId != null) Heard.Add(screen.OnceId);
        if (online != null) online.HearNpcLine(npc, screen.Key);
    }

    // ── The day ──────────────────────────────────────────────────────────────────────────────

    private static void CheckDay(OnlineGameState online)
    {
        int day = FarmDayClock.Instance != null ? FarmDayClock.Instance.Day : 1;
        string farmer = StartupSession.Farmer?.name ?? "";
        if (farmer != loadedFarmer)
        {
            Heard.Clear();
            Answered.Clear();
        }
        else if (day == loadedDay) return;
        loadedFarmer = farmer;
        loadedDay = day;
        Stacks.Clear();
    }

    /// <summary>NPC.CurrentDialogue: the line of the day is chosen the first time it is asked for.</summary>
    private static DialogueStack StackOf(string npc, OnlineGameState online)
    {
        CheckDay(online);
        if (Stacks.TryGetValue(npc, out DialogueStack stack)) return stack;
        Stacks[npc] = stack = new DialogueStack();
        var lines = LinesOf(npc);
        if (lines == null) return stack;
        DialogueFacts facts = Facts(online);
        var rainy = LinesOf(DialogueKeys.Rainy);
        string rainyLine = null;
        bool hasRainyLine = rainy != null && rainy.TryGetValue(npc, out rainyLine);
        NpcHome.All.TryGetValue(npc, out NpcHome home);
        string key = DialogueKeys.ForDay(npc, lines, hasRainyLine, facts, Hearts(npc, online), home?.Tile.X ?? 0, home?.Tile.Y ?? 0, FarmSeed());
        if (key != null) stack.Push(new DialogueText(key == DialogueKeys.Rainy ? rainyLine : lines[key], key, lines, facts));
        return stack;
    }

    /// <summary>Stands in for Game1.uniqueIDForThisGame: the same every time this farmer plays.</summary>
    private static int FarmSeed()
    {
        uint seed = 2166136261;
        foreach (char c in StartupSession.Farmer?.name ?? "") seed = (seed ^ c) * 16777619;
        return (int)(seed & 0x3fffffff);
    }

    private static IReadOnlyDictionary<string, string> LinesOf(string npc)
    {
        if (Files.TryGetValue(npc, out var lines)) return lines;
        var others = Resources.Load<NpcDialogueFiles>("NpcDialogueFiles");
        TextAsset file = npc switch
        {
            DialogueKeys.Rainy => others != null ? others.rainy : null,
            "Krobus" => others != null ? others.krobus : null,
            "Dwarf" => others != null ? others.dwarf : null,
            "Mister Qi" => others != null ? others.misterQi : null,
            _ => Resources.Load<NpcCatalog>("NpcCatalog")?.characters?.Find(character => character != null && character.name == npc)?.dialogue
        };
        Dictionary<string, string> read = null;
        try { read = file == null ? null : JsonConvert.DeserializeObject<Dictionary<string, string>>(file.text); }
        catch (JsonException error) { Debug.LogWarning($"[NPC] Invalid dialogue {npc}: {error.Message}"); }
        return Files[npc] = read;
    }

    private static int Hearts(string npc, OnlineGameState online) =>
        online != null ? Mathf.Max(0, online.GetNpcFriendshipPoints(npc)) / 250 : 0;

    private static bool HasSeen(OnlineGameState online, string flag) =>
        online != null && online.Snapshot?.milestones?.HasSeen(flag) == true;

    internal static DialogueFacts Facts(OnlineGameState online)
    {
        FarmDayClock clock = FarmDayClock.Instance;
        CreatedFarmer farmer = StartupSession.Farmer;
        if (online == null) online = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>();
        OnlineDialogueStatus status = online != null ? online.Snapshot?.dialogue : null;
        return new DialogueFacts
        {
            AbsoluteDay = Mathf.Max(1, clock != null ? clock.Day : 1),
            Raining = clock != null && clock.IsRainingToday,
            CommunityCenterOpen = HasSeen(online, "community_opening"),
            BusRepaired = DesertBus.IsRunning,
            Male = farmer == null || farmer.gender != 1,
            Farmer = string.IsNullOrEmpty(farmer?.name) ? "farmer" : farmer.name,
            Farm = farmer?.farmName ?? "",
            Favorite = farmer?.favoriteThing ?? "",
            Pet = (online != null ? online.Snapshot?.milestones?.petName : null) ?? "",
            Answered = id => Answered.Contains(id) || status?.answers != null && Array.IndexOf(status.answers, id) >= 0,
            Mail = flag => Heard.Contains(flag) || status?.heard != null && Array.IndexOf(status.heard, flag) >= 0 ||
                HasSeen(online, flag),
            Topics = status?.topics ?? Array.Empty<string>(),
            Random = Random,
            RandomName = RandomName.Next,
            Time = () => LocationWarp.FormatTime(clock != null ? clock.TimeOfDay : 600)
        };
    }
}
