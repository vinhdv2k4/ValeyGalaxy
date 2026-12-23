using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Letters from the server (PlayerNotices): shown one at a time when nothing else is on the screen, marked read once shown.</summary>
public sealed partial class OnlineGameState
{
    private const float NoticeCheckSeconds = 30f;
    private readonly Queue<StartupApiClient.PlayerNotice> notices = new();
    private float nextNoticeCheck;
    private bool checkingNotices;

    /// <summary>Something just happened that sends a letter: do not wait for the next look.</summary>
    internal void CheckNoticesSoon() => nextNoticeCheck = 0f;

    private void TickNotices()
    {
        if (api == null || !api.IsSignedIn) return;
        if (notices.Count > 0)
        {
            if (GameUi.IsMenuOrInventoryOpen || FarmDayClock.Instance?.IsTimeStopped == true) return;
            var notice = notices.Dequeue();
            NpcConversation.ShowLetter(notice.body, false, null);
            StartCoroutine(api.ReadNotice(notice.id));
            Reload();
            return;
        }
        if (checkingNotices || Time.unscaledTime < nextNoticeCheck) return;
        nextNoticeCheck = Time.unscaledTime + NoticeCheckSeconds;
        checkingNotices = true;
        StartCoroutine(FetchNotices());
    }

    private IEnumerator FetchNotices()
    {
        yield return api.GetNotices((list, _) =>
        {
            foreach (var notice in list?.notices ?? System.Array.Empty<StartupApiClient.PlayerNotice>()) notices.Enqueue(notice);
        });
        checkingNotices = false;
    }
}
