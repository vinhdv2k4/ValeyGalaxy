using System;

/// <summary>The valley's code-defined story places and the Trash Bear: the server decides, the snapshot it sends back is applied.</summary>
public sealed partial class OnlineGameState
{
    /// <summary>"krobus", "talisman", "statue", "goblin", "goblin_gift" or "bouncer" (server: ValleyStory.cs).</summary>
    internal void TakeStoryStep(string step, int slot, Action<string> done) =>
        StartCoroutine(AtPlace(callback => api.TakeStoryStep(step, slot, callback), done));

    internal void FeedTrashBear(int slot, Action<string> done) =>
        StartCoroutine(AtPlace(callback => api.FeedTrashBear(slot, callback), done));
}
