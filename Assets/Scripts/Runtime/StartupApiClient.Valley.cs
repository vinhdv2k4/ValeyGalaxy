using System;
using System.Collections;

public sealed partial class StartupApiClient
{
    [Serializable] private sealed class StoryStepBody { public string requestId, step; public int slot = -1; }

    /// <summary>One of the valley's story places, with the thing in a bag slot where one is asked for.</summary>
    public IEnumerator TakeStoryStep(string step, int slot, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/story-step", new StoryStepBody { requestId = NewRequest(), step = step, slot = slot }, done);

    public IEnumerator FeedTrashBear(int slot, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/secrets/trash-bear", new StoryStepBody { requestId = NewRequest(), slot = slot }, done);
}
