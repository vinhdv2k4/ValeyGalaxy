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
