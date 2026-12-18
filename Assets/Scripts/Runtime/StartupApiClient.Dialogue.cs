using System;
using System.Collections;

/// <summary>The lines of villagers that do something, and the answers to their questions.</summary>
public sealed partial class StartupApiClient
{
    [Serializable] private sealed class NpcLineBody { public string requestId, npc, key; }
    [Serializable] private sealed class NpcAnswerBody { public string requestId, npc, key; public int choice; }

    internal IEnumerator HearNpcLine(string npc, string key, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/npc/line", new NpcLineBody { requestId = NewRequest(), npc = npc, key = key }, done);

    internal IEnumerator AnswerNpc(string npc, string key, int choice, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/npc/answer",
            new NpcAnswerBody { requestId = NewRequest(), npc = npc, key = key, choice = choice }, done);
}
