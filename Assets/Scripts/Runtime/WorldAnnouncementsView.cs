using System;
using System.Text.RegularExpressions;

/// <summary>
/// Multiplayer.globalChatInfoMessage without a chat box: each message for everyone (a horse named,
/// ...) is shown once as a HUD message. Messages already there when the farmer joins are skipped.
/// </summary>
internal static class WorldAnnouncementsView
{
    private static long lastShown = -1;
    // "[npc:Abigail]": a villager, shown under the name used here.
    private static readonly Regex VillagerToken = new(@"\[npc:(\w+)\]", RegexOptions.Compiled);

    internal static void Show(StartupApiClient.AnnouncementDto[] messages)
    {
        long newest = Math.Max(lastShown, 0);
        if (messages != null)
            foreach (var message in messages)
            {
                if (message == null || message.id <= lastShown) continue;
                if (lastShown >= 0) HudToast.Show(VillagerToken.Replace(message.text,
                    match => NpcNames.Of(match.Groups[1].Value)), null);
                newest = Math.Max(newest, message.id);
            }
        lastShown = newest;
    }
}
