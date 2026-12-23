/// <summary>
/// "Bí mật của Người Giữ Mạch": every villager keeps one keepsake from the farmer's grandfather and
/// hands it over the first time the farmer talks to them at 8 hearts (2000 points). The spouse is the
/// exception: they are already family and grandpa never asked them to keep anything. Once every other
/// keepsake is collected the farmer makes the final choice (good or bad ending), once and for good.
/// See docs/grandpa-story.vi.md for the story itself.
/// </summary>
public static class GrandpaSecret
{
    public const int KeepsakeHearts = 8;
    public const int KeepsakePoints = KeepsakeHearts * 250;
    public const string ItemPrefix = "keepsake_";
    public const string GoodEnding = "good";
    public const string BadEnding = "bad";

    /// <summary>Good ending: the whole valley shares the seal, +2 hearts with everyone.</summary>
    public const int GoodEndingFriendship = 500;
    /// <summary>Bad ending: the valley forgets the farmer (-4 hearts) and the broken seal pays in gold.</summary>
    public const int BadEndingFriendship = -1000;
    public const long BadEndingGold = 20_000;

    /// <summary>The villagers who keep a keepsake (internal NPC ids; display names live on the client).</summary>
    public static readonly string[] Keepers =
    [
        "George", "Evelyn", "Clint", "Demetrius", "Lewis", "Linus",
        "Marnie", "Willy", "Gus", "Pierre", "Jodi", "Kent",
        "Robin", "Leah", "Elliott", "Harvey", "Emily", "Caroline", "Pam", "Sandy",
        "Penny", "Maru", "Haley", "Alex", "Abigail", "Sebastian", "Sam", "Shane", "Vincent", "Jas"
    ];

    public static string ItemId(string npc) => ItemPrefix + npc;

    public static bool IsKeepsake(string itemId) =>
        itemId.StartsWith(ItemPrefix, StringComparison.Ordinal) &&
        Array.IndexOf(Keepers, itemId[ItemPrefix.Length..]) >= 0;

    /// <summary>The keepsakes this farmer needs: everyone but their spouse.</summary>
    public static string[] Required(PlayerProgress progress) =>
        Keepers.Where(npc => !string.Equals(npc, progress.Spouse, StringComparison.Ordinal)).ToArray();

    public static bool AllCollected(PlayerProgress progress) =>
        Required(progress).All(progress.GrandpaKeepsakes.Contains);

    /// <summary>Whether <paramref name="npc"/>, at <paramref name="points"/> friendship, hands their keepsake over now.</summary>
    public static bool IsDue(PlayerProgress progress, string npc, int points) =>
        Array.IndexOf(Keepers, npc) >= 0 &&
        !string.Equals(npc, progress.Spouse, StringComparison.Ordinal) &&
        !progress.GrandpaKeepsakes.Contains(npc) &&
        points >= KeepsakePoints;
}

/// <summary>Sent once with the talk that hands a keepsake over (or tried to, with a full bag).</summary>
public record KeepsakeOffer(string Npc, string ItemId, bool Received);

public record GrandpaChoiceRequest(Guid RequestId, string? Choice);

public static partial class GameStateEndpoints
{
    /// <summary>Talking to a keeper at 8 hearts: the keepsake goes into the bag when there is room.</summary>
    private static void OfferKeepsake(StateDocument doc, GameDb db, string npc)
    {
        // The friendship table is the record (AdjustFriendship may have just changed it).
        int points = db.NpcFriendships.Local.FirstOrDefault(row => row.UserId == doc.UserId && row.NpcName == npc)?.Points
            ?? db.NpcFriendships.Where(row => row.UserId == doc.UserId && row.NpcName == npc)
                .Select(row => (int?)row.Points).SingleOrDefault()
            ?? doc.Progress.FriendshipPoints.GetValueOrDefault(npc);
        if (!GrandpaSecret.IsDue(doc.Progress, npc, points)) return;
        string itemId = GrandpaSecret.ItemId(npc);
        bool room = CanAdd(doc.Inventory, itemId, 1, 1, doc.BagSize);
        if (room)
        {
            Add(doc.Inventory, itemId, 1, 1, doc.BagSize);
            doc.Progress.GrandpaKeepsakes.Add(npc);
        }
        doc.KeepsakeOffer = new KeepsakeOffer(npc, itemId, room);
    }

    private static void MapGrandpaSecret(WebApplication app)
    {
        // The night with no moon: once every keepsake is collected the farmer chooses, for good.
        app.MapPost("/api/game/grandpa/choose", async (HttpRequest request, GrandpaChoiceRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (input.Choice is not (GrandpaSecret.GoodEnding or GrandpaSecret.BadEnding))
                    return "Lựa chọn không hợp lệ.";
                if (doc.Progress.GrandpaEnding != null) return "Bạn đã đưa ra lựa chọn của mình rồi.";
                if (!GrandpaSecret.AllCollected(doc.Progress))
                    return "Bạn chưa thu thập đủ kỷ vật của ông.";
                doc.Progress.GrandpaEnding = input.Choice;
                bool good = input.Choice == GrandpaSecret.GoodEnding;
                foreach (string npc in GrandpaSecret.Keepers)
                    AdjustFriendship(doc, db, npc, good ? GrandpaSecret.GoodEndingFriendship : GrandpaSecret.BadEndingFriendship);
                if (!good) doc.Gain(GrandpaSecret.BadEndingGold, MoneyReason.Story);
                return null;
            }));
    }
}
