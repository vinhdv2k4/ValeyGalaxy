using System;
using System.Collections;

/// <summary>Skill level-ups (see NightResultsMenu).</summary>
public sealed partial class StartupApiClient
{
    /// <summary>LevelUpMenu.okButtonClicked: the night's screen for (skill, level) is done.</summary>
    internal IEnumerator FinishLevelUp(int skill, int level, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/levelup", new LevelUpBody { requestId = Guid.NewGuid().ToString(), skill = skill, level = level }, done);

    [Serializable] private sealed class LevelUpBody { public string requestId; public int skill, level; }
}
