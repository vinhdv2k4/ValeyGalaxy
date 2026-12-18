using System;
using System.Collections;
using System.Collections.Generic;

/// <summary>What the farmer has answered and heard, and what is being talked about (the server's DialogueStatus).</summary>
[Serializable]
public sealed class OnlineDialogueStatus
{
    /// <summary>Farmer.dialogueQuestionsAnswered.</summary>
    public int[] answers;
    /// <summary>Mail flags of the lines said once: "$1" ids and "Abigail_Introduction".</summary>
    public string[] heard;
    /// <summary>Farmer.activeDialogueEvents.</summary>
    public string[] topics;
    /// <summary>The object handed over with the line this snapshot answers; empty otherwise.</summary>
    public string gift;
}

/// <summary>What the villagers' lines do is decided by the server (GameStateEndpoints.Dialogue.cs).</summary>
public sealed partial class OnlineGameState
{
    private readonly Queue<Func<Action<OnlineGameSnapshot, string>, IEnumerator>> dialogueCalls = new();
    private bool sendingDialogue;

    /// <summary>The farmer has read a line that comes once or brings a present.</summary>
    internal void HearNpcLine(string npc, string key) => QueueDialogue(npc, done => api.HearNpcLine(npc, key, done));

    /// <summary>Dialogue.chooseResponse: the answer picked from the question in the line <paramref name="key"/>.</summary>
    internal void AnswerNpc(string npc, string key, int choice) => QueueDialogue(npc, done => api.AnswerNpc(npc, key, choice, done));

    private void QueueDialogue(string npc, Func<Action<OnlineGameSnapshot, string>, IEnumerator> call)
    {
        if (api == null || !api.IsSignedIn || Snapshot == null || string.IsNullOrEmpty(npc)) return;
        dialogueCalls.Enqueue(call);
        if (!sendingDialogue) StartCoroutine(SendDialogue());
    }

    // One at a time: the answer to a question comes after the news before it.
    private IEnumerator SendDialogue()
    {
        sendingDialogue = true;
        while (dialogueCalls.Count > 0)
        {
            var call = dialogueCalls.Dequeue();
            // The server checks which map the farmer stands on.
            yield return PushPresence();
            bool again = true;
            for (int attempt = 0; again && attempt < 3; attempt++)
                yield return call((snapshot, error) =>
                {
                    again = ApiErrorCodes.Is(error, ApiErrorCodes.StateChanged);
                    if (!string.IsNullOrEmpty(error)) return;
                    ApplyResult(snapshot, null);
                    RefreshNpcFriendships();
                    ItemData gift = string.IsNullOrEmpty(snapshot?.dialogue?.gift) ? null : ResolveItem(snapshot.dialogue.gift);
                    if (gift != null) HudToast.ShowItem(gift, 1);
                });
        }
        sendingDialogue = false;
    }
}
