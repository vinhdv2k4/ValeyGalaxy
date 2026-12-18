using System;
using System.Collections;

/// <summary>Friendship endpoints beside the gift and the daily talk.</summary>
public sealed partial class StartupApiClient
{
    internal IEnumerator ReportNpcHit(string npc, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/npc/hit", new TalkBody { requestId = NewRequest(), npc = npc }, done);
}
