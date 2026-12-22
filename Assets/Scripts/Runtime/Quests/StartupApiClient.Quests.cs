using System;
using System.Collections;

/// <summary>The quest log endpoints.</summary>
public sealed partial class StartupApiClient
{
    [Serializable] private sealed class QuestBody { public string requestId, quest; }
    [Serializable] private sealed class QuestTurnInBody { public string requestId, npc; public int slot; }
    [Serializable] private sealed class QuestViewedBody { public string requestId; public string[] keys; }
    [Serializable] private sealed class MonsterKillBody
    {
        public string requestId, kind;
        public int floor, visit, tileX, tileY, color = -1;
        public bool special, held;
    }

    private static string NewRequest() => Guid.NewGuid().ToString();

    public IEnumerator AcceptQuest(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/quests/accept", new QuestBody { requestId = NewRequest() }, done);

    public IEnumerator TurnInQuest(string npc, int slot, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/quests/turnin", new QuestTurnInBody { requestId = NewRequest(), npc = npc, slot = slot }, done);

    public IEnumerator ClaimQuest(string quest, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/quests/claim", new QuestBody { requestId = NewRequest(), quest = quest }, done);

    public IEnumerator CancelQuest(string quest, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/quests/cancel", new QuestBody { requestId = NewRequest(), quest = quest }, done);

    public IEnumerator MarkQuestsViewed(string[] keys, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/quests/viewed", new QuestViewedBody { requestId = NewRequest(), keys = keys }, done);

    [Serializable] private sealed class OrderBody { public string requestId, order; }
    [Serializable] private sealed class DropBoxBody { public string requestId, box, action; public int slot, amount; }
    [Serializable] private sealed class ArrivalBody { public string requestId, location; }

    public IEnumerator AcceptOrder(string order, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/orders/accept", new OrderBody { requestId = NewRequest(), order = order }, done);

    /// <summary>A drop box: "place" from a bag slot, "take" from one of its own, "confirm" as it closes.</summary>
    public IEnumerator UseDropBox(string box, string action, int slot, int amount, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/orders/box", new DropBoxBody { requestId = NewRequest(), box = box, action = action, slot = slot, amount = amount }, done);

    public IEnumerator DeliverForOrder(string npc, int slot, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/orders/deliver", new QuestTurnInBody { requestId = NewRequest(), npc = npc, slot = slot }, done);

    public IEnumerator TakeReturned(int slot, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/orders/returned", new DropBoxBody { requestId = NewRequest(), slot = slot, amount = int.MaxValue }, done);

    public IEnumerator ArriveForQuest(string location, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/quests/arrive", new ArrivalBody { requestId = NewRequest(), location = location }, done);

    /// <summary>One of the places of Mr. Qi's hunt, with the thing in a bag slot.</summary>
    public IEnumerator TakeQiStep(string step, int slot, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/quests/qi", new QuestTurnInBody { requestId = NewRequest(), npc = step, slot = slot }, done);

    public IEnumerator ReadQuestLetter(string letter, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/quests/letter", new QuestBody { requestId = NewRequest(), quest = letter }, done);

    [Serializable] private sealed class SecretNoteBody { public string requestId, secret; public int slot = -1, minute; }

    /// <summary>A secret note of the bag: it is used up.</summary>
    public IEnumerator ReadSecretNote(int slot, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/notes/read", new SecretNoteBody { requestId = NewRequest(), slot = slot }, done);

    /// <summary>What a note points to in Town: "lewis", "charm", "plush" or "bush".</summary>
    public IEnumerator FindNoteSecret(string secret, int minute, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/notes/secret", new SecretNoteBody { requestId = NewRequest(), secret = secret, minute = minute }, done);

    public IEnumerator ReturnNecklace(string npc, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/notes/necklace", new QuestTurnInBody { requestId = NewRequest(), npc = npc, slot = -1 }, done);

    [Serializable] private sealed class TalkBody { public string requestId, npc; }

    public IEnumerator RecordTalk(string npc, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/npc/talk", new TalkBody { requestId = NewRequest(), npc = npc }, done);

    [Serializable] private sealed class GrandpaChoiceBody { public string requestId, choice; }

    /// <summary>The final choice of grandpa's story: "good" or "bad".</summary>
    public IEnumerator ChooseGrandpaEnding(string choice, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/grandpa/choose", new GrandpaChoiceBody { requestId = NewRequest(), choice = choice }, done);

    /// <summary>A mine monster killed on a floor visit, where it died, its special item and a slime's colour.</summary>
    public IEnumerator ReportMonsterKill(string kind, int floor, int visit, int tileX, int tileY, bool special, int color,
        bool held, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/mine/kill", new MonsterKillBody
        {
            requestId = NewRequest(), kind = kind, floor = floor, visit = visit, tileX = tileX, tileY = tileY,
            special = special, color = color, held = held
        }, done);
}
