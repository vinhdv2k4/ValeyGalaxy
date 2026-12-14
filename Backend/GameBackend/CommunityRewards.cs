public static partial class GameStateEndpoints
{
    /// <summary>
    /// CommunityCenter.doAreaCompleteReward: a restored room's reward is mailed for tomorrow, so it
    /// arrives the next morning, and that night one repair is shown while the farmer sleeps
    /// (Utility.pickFarmEvent's WorldChangeEvent): the Junimos', or Joja's for a Joja member.
    /// Every way a room can be finished (bundles, the milestone board, Joja, admin tools) ends in
    /// Milestones.Rooms; this notes the day it happened and gives the rewards the server owns.
    /// </summary>
    private static class CommunityRewards
    {
        public const string Bulletin = "bulletin";

        /// <summary>The Bulletin Board's +2 hearts (500 points) with every villager, given once.</summary>
        public const int BulletinFriendship = 500;
        private const string BulletinRewardGiven = "ccBulletinReward";

        // The night repairs in the order pickFarmEvent checks their mail: Pantry, Vault, Boiler Room,
        // Crafts Room, Fish Tank. Every room restored that day has its repair shown, one after another.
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
            foreach (string room in milestones.Rooms)
                milestones.RoomDays.TryAdd(room, doc.GameDay);
            if (!milestones.RewardArrived(Bulletin, doc.GameDay) || !milestones.Seen.Add(BulletinRewardGiven)) return;
            var friends = db.NpcFriendships.Where(f => f.UserId == doc.UserId)
                .ToDictionary(f => f.NpcName, StringComparer.Ordinal);
            foreach (string npc in NpcGiftTastes.KnownNpcs)
            {
                if (!friends.TryGetValue(npc, out var friendship))
                {
                    friendship = new NpcFriendship { UserId = doc.UserId, NpcName = npc };
                    db.NpcFriendships.Add(friendship);
                }
                friendship.Points = Math.Clamp(friendship.Points + BulletinFriendship, 0, 2500);
                doc.Progress.FriendshipPoints[npc] = friendship.Points;
            }
        }

        /// <summary>The repairs shown tonight: every room restored on the day that just ended, in order.</summary>
        public static NightEventRecord? PickNightScene(StateDocument doc, int endedDay, int morning)
        {
            var days = doc.Progress.Milestones.RoomDays;
            var scenes = NightScenes.Where(entry => days.TryGetValue(entry.Room, out int day) && day == endedDay)
                .Select(entry => entry.Scene).ToArray();
            return scenes.Length == 0 ? null : new NightEventRecord(morning, scenes[0], IsJojaMember(doc), scenes);
        }
    }
}

/// <summary>A night event shown before the farmer wakes on <paramref name="Day"/>.</summary>
public record NightEventRecord(int Day, string Scene, bool Joja, string[]? Scenes = null);
