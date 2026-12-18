/// <summary>What the farmer's villagers think of them (the server's NpcFriendships).</summary>
public sealed partial class OnlineGameState
{
    /// <summary>Grows with every list of friendships received, so the social page knows when to sort again.</summary>
    internal int FriendshipsVersion { get; private set; }
    internal bool FriendshipsLoaded => FriendshipsVersion > 0;

    /// <summary>Farmer.friendshipData has the villager (SocialPage.defaultFriendships: Robin and Lewis from the start).</summary>
    internal bool HasMet(string npc) => npc is "Robin" or "Lewis" || GetNpcFriendship(npc) != null;

    /// <summary>NPC.getHitByPlayer: a slingshot shot landed on a villager (-30).</summary>
    internal void ReportNpcHit(string npc)
    {
        if (api == null || !api.IsSignedIn || Snapshot == null || string.IsNullOrEmpty(npc)) return;
        StartCoroutine(api.ReportNpcHit(npc, (snapshot, error) =>
        {
            if (!string.IsNullOrEmpty(error)) return;
            ApplyResult(snapshot, null);
            RefreshNpcFriendships();
        }));
    }
}
