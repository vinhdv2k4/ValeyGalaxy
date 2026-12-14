using System;

/// <summary>
/// Multiplayer.globalChatInfoMessage without a chat box: each message for everyone (a horse named,
/// ...) is shown once as a HUD message. Messages already there when the farmer joins are skipped.
/// </summary>
internal static class WorldAnnouncementsView
{
    private static long lastShown = -1;

    internal static void Show(StartupApiClient.AnnouncementDto[] messages)
    {
        long newest = Math.Max(lastShown, 0);
        if (messages != null)
            foreach (var message in messages)
            {
                if (message == null || message.id <= lastShown) continue;
                if (lastShown >= 0) HudToast.Show(message.text, null);
                newest = Math.Max(newest, message.id);
            }
        lastShown = newest;
    }
}
