public static partial class GameStateEndpoints
{
    /// <summary>
    /// CommunityCenter.doAreaCompleteReward: a restored room's reward is mailed for tomorrow, so it
    /// arrives the next morning, and that night one repair is shown while the farmer sleeps
    /// (Utility.pickFarmEvent's WorldChangeEvent): the Junimos', or Joja's for a room Joja did.
    /// Every way a room can be finished (bundles, Joja, admin tools) ends in
    /// Milestones.Rooms; this notes the day it happened and gives the rewards the server owns.
    /// </summary>
    private static class CommunityRewards
    {
        public const string Bulletin = "bulletin";

        /// <summary>The Bulletin Board's +2 hearts (500 points) with every villager, given once.</summary>
        public const int BulletinFriendship = 500;
        private const string BulletinRewardGiven = "ccBulletinReward";

        // The night repairs in the order pickFarmEvent checks their mail: Pantry, Vault, Boiler Room,
        // Crafts Room, Fish Tank. Only the first is shown; the others are simply done in the morning.
        private static readonly (string Room, string Scene)[] NightScenes =
        {
            ("pantry", "greenhouse"), ("vault", "bus"), ("boiler", "minecarts"), ("crafts", "bridge"), ("fish", "boulder")
        };

        public static void Apply(StateDocument doc, GameDb db)
        {
            var milestones = doc.Progress.Milestones;
            // A room undone (admin tools) forgets its day, so restoring it again shows its repair again.
            foreach (string room in milestones.RoomDays.Keys.ToArray())
                if (!milestones.Rooms.Contains(room)) milestones.RoomDays.Remove(room);
            foreach (string flag in milestones.MailDays.Keys.ToArray())
                if (!milestones.Seen.Contains(flag)) milestones.MailDays.Remove(flag);
            foreach (string room in milestones.Rooms)
                milestones.RoomDays.TryAdd(room, doc.GameDay);
            if (!milestones.RewardArrived(Bulletin, doc.GameDay) || !milestones.Seen.Add(BulletinRewardGiven)) return;
            // LetterViewerMenu "ccBulletinThankYou": every villager met who is not a bachelor or bachelorette.
            foreach (string npc in NpcGiftTastes.KnownNpcs)
                if (!NpcFriendshipRules.IsDatable(npc)) AdjustFriendship(doc, db, npc, BulletinFriendship);
        }

        /// <summary>The change to the world shown tonight, or null (Utility.pickFarmEvent down to WorldChangeEvent(12)).</summary>
        public static NightEventRecord? PickNightScene(StateDocument doc, int endedDay, int morning, bool rainTonight)
        {
            var milestones = doc.Progress.Milestones;
            // Day 31 (summer 3) is the train station's earthquake, before everything else.
            if (morning == 31) return null;
            foreach (var (room, scene) in NightScenes)
                if (milestones.RoomDays.TryGetValue(room, out int day) && day == endedDay)
                    return new NightEventRecord(morning, scene, milestones.Seen.Contains("joja_" + room), [scene]);
            if (milestones.MailDays.TryGetValue(MovieTheaterFlag, out int built) && built == endedDay)
            {
                BeginTopic(doc, "movieTheater");
                return new NightEventRecord(morning, "theater", milestones.Seen.Contains(JojaTheaterFlag), ["theater"]);
            }
            if (!rainTonight || !milestones.Seen.Contains("community_opening") ||
                milestones.Seen.Contains(AbandonedMartFlag) || milestones.Seen.Contains(MovieTheaterFlag)) return null;
            // WorldChangeEvent(12): lightning opens the door of the JojaMart nobody wants any more.
            milestones.Seen.Add(AbandonedMartFlag);
            return new NightEventRecord(morning, "lightning", false, ["lightning"]);
        }
    }

    internal const string AbandonedMart = "AbandonedJojaMart", AbandonedMartFlag = "abandonedJojaMartAccessible";

    /// <summary>The way into the abandoned JojaMart: from the lightning until the movie theater is on its way.</summary>
    private static bool AbandonedMartOpen(StateDocument doc) =>
        doc.Progress.Milestones.Seen.Contains(AbandonedMartFlag) && !doc.Progress.Milestones.Seen.Contains(MovieTheaterFlag);

    // ── Robin's community upgrades (GameLocation.communityUpgradeAccept, Town.DayUpdate) ─────

    internal const string PamHouseFlag = "pamHouseUpgrade", ShortcutsFlag = "communityUpgradeShortcuts";
    private const int PamHousePrice = 500_000, PamHouseWood = 950, ShortcutsPrice = 300_000, CommunityUpgradeDays = 3;

    private static bool CommunityUpgradePending(StateDocument doc) => doc.Progress.CommunityUpgradeDay > doc.GameDay;

    /// <summary>Robin builds Pam and Penny a house, then the shortcuts between the maps, once the farmer's own is complete.</summary>
    private static string? OrderCommunityUpgrade(StateDocument doc)
    {
        var milestones = doc.Progress.Milestones;
        if (HouseUpgradePending(doc) || HouseLevel(doc, doc.GameDay) < 3) return "Robin muốn hoàn thành ngôi nhà của bạn trước.";
        if (milestones.Rooms.Count < BundleAreas.Length && !JojaMemberArrived(doc)) return "Robin chưa nhận dự án cộng đồng.";
        if (RanchConstructionPending(doc) || CommunityUpgradePending(doc)) return "Robin đang bận thi công.";
        if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "ScienceHouse", 8, 19, 2.5f)) return "Hãy đứng ở quầy của Robin.";
        if (ShopClosedReason(doc, "Robin") is string closed) return closed;
        bool pam = !milestones.Seen.Contains(PamHouseFlag);
        if (!pam && milestones.Seen.Contains(ShortcutsFlag)) return "Mọi dự án cộng đồng đã hoàn tất.";
        if (doc.Money < (pam ? PamHousePrice : ShortcutsPrice)) return GameErrors.NotEnoughMoney;
        if (pam && !TakeItems(doc.Inventory, "wood", PamHouseWood)) return $"Bạn cần {PamHouseWood} Gỗ.";
        doc.Spend(pam ? PamHousePrice : ShortcutsPrice, MoneyReason.Community);
        doc.Progress.CommunityUpgradeDay = doc.GameDay + CommunityUpgradeDays;
        return null;
    }

    /// <summary>Town.DayUpdate when daysUntilCommunityUpgrade reaches 0.</summary>
    private static void CommunityUpgradeMorning(StateDocument doc, GameDb db, int day)
    {
        if (doc.Progress.CommunityUpgradeDay == 0 || day < doc.Progress.CommunityUpgradeDay) return;
        doc.Progress.CommunityUpgradeDay = 0;
        if (doc.Progress.Milestones.Seen.Add(PamHouseFlag)) AdjustFriendship(doc, db, "Pam", 1000);
        else doc.Progress.Milestones.Seen.Add(ShortcutsFlag);
    }
}

/// <summary>A night event shown before the farmer wakes on <paramref name="Day"/>.</summary>
public record NightEventRecord(int Day, string Scene, bool Joja, string[]? Scenes = null);
