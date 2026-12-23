using System.Collections;
using System.Text;
using UnityEngine;

/// <summary>
/// Prizes kept by the server until the bag has room: a season's rare seeds, and what is left of the
/// old daily leaderboard. They are claimed into the bag and presented.
/// </summary>
public sealed partial class OnlineGameState
{
    private const float LeaderRewardCheckSeconds = 60f;
    private float nextLeaderRewardCheck;
    private bool checkingLeaderRewards;
    private bool leaderRewardBlockedNoticeShown;

    private void TickLeaderRewards()
    {
        if (checkingLeaderRewards || api == null || !api.IsSignedIn ||
            Time.unscaledTime < nextLeaderRewardCheck) return;
        nextLeaderRewardCheck = Time.unscaledTime + LeaderRewardCheckSeconds;
        StartCoroutine(CheckLeaderRewards());
    }

    private IEnumerator CheckLeaderRewards()
    {
        checkingLeaderRewards = true;
        StartupApiClient.LeaderRewardList waiting = null;
        yield return api.GetLeaderRewards((list, error) => waiting = error == null ? list : null);
        if (waiting?.rewards == null || waiting.rewards.Length == 0)
        {
            checkingLeaderRewards = false;
            yield break;
        }

        string claimError = null;
        OnlineGameSnapshot claimed = null;
        yield return api.ClaimLeaderRewards((snapshot, error) => { claimed = snapshot; claimError = error; });
        checkingLeaderRewards = false;
        if (claimError != null)
        {
            // A full bag keeps the prizes waiting and they are retried every check; the notice is
            // shown once, not every minute, until the prizes finally reach the bag.
            if (!leaderRewardBlockedNoticeShown) NpcConversation.ShowNotice(claimError);
            leaderRewardBlockedNoticeShown = true;
            yield break;
        }
        leaderRewardBlockedNoticeShown = false;
        ApplyResult(claimed, null);
        foreach (var reward in waiting.rewards) PresentLeaderReward(reward);
    }

    private void PresentLeaderReward(StartupApiClient.LeaderReward reward)
    {
        var text = new StringBuilder();
        // "season:year:season" is a season's milestone; a date is a day of the old daily leaderboard.
        if (reward.day.StartsWith("season:", System.StringComparison.Ordinal)) text.Append("Thưởng mốc doanh thu cuối mùa: ");
        else text.Append("Bạn đứng #").Append(reward.rank).Append(" bảng xếp hạng thu nhập ngày ")
            .Append(FormatDay(reward.day)).Append("! Phần thưởng: ");
        Sprite icon = null;
        for (int i = 0; i < (reward.items?.Length ?? 0); i++)
        {
            var prize = reward.items[i];
            var item = ResolveItem(prize.itemId);
            if (icon == null) icon = item?.GetIcon();
            if (i > 0) text.Append(", ");
            text.Append(prize.amount).Append(" ").Append(item != null ? item.displayName : prize.itemId);
        }
        text.Append('.');
        string followUp = reward.fairy
            ? "Nàng tiên mùa màng sẽ ghé nông trại của bạn vào một đêm có cây đang lớn."
            : null;
        var player = GetComponent<NetworkPlayerController>();
        if (player != null) player.PresentReward(icon, text.ToString(), "getNewSpecialItem", followUp);
        else NpcConversation.ShowNotice(text.ToString());
    }

    private static string FormatDay(string isoDay) =>
        System.DateTime.TryParseExact(isoDay, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var date) ? date.ToString("dd/MM") : isoDay;
}
