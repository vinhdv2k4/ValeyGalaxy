using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

/// <summary>NPC friendship and gifts (NPC.receiveGift).</summary>
public static partial class GameStateEndpoints
{
    private static void MapNpcFriendships(WebApplication app)
    {
        app.MapGet("/api/game/npc/friendships", async (HttpRequest request, GameDb db) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            var friends = await db.NpcFriendships.AsNoTracking()
                .Where(f => f.UserId == userId.Value)
                .Select(f => new NpcFriendshipDto(f.NpcName, f.Points, f.LastGiftDay,
                    f.GiftsThisWeek)).ToArrayAsync();
            return Results.Ok(new NpcFriendshipListResponse(friends));
        });

        app.MapPost("/api/game/npc/gift", async (HttpRequest request, NpcGiftRequest input,
            GameDb db, IItemCatalog catalog) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            if (string.IsNullOrWhiteSpace(input.NpcName) || !NpcGiftTastes.IsKnownNpc(input.NpcName))
                return Results.BadRequest(new ApiError("Không thể tặng quà cho người này."));
            var friendship = await db.NpcFriendships.SingleOrDefaultAsync(f =>
                f.UserId == userId.Value && f.NpcName == input.NpcName);
            return await Change(request, db, input.RequestId, doc =>
            {
                if (input.Slot < 0 || input.Slot >= doc.BagSize ||
                    string.IsNullOrWhiteSpace(input.ItemId)) return "Ô quà tặng không hợp lệ.";
                var stack = doc.Inventory.Find(s => s.Slot == input.Slot);
                if (stack == null || stack.ItemId != input.ItemId || stack.Amount < 1 ||
                    !catalog.TryGet(stack.ItemId, out var item) || item.IsTool ||
                    item.Category is "Seeds" or "BigCraftable" or "Furniture" or "Keepsake" or "Special")
                    return "Không thể tặng món đồ này.";
                // WorldDate.TotalSundayWeeks: the gift week starts on Sunday (spring 1 is a Monday).
                int week = doc.GameDay / 7;
                // NPC.tryToReceiveActiveObject: one gift a day, two a week, but a birthday gift
                // is always accepted.
                bool birthday = NpcGiftTastes.IsBirthday(input.NpcName!, doc.GameDay);
                if (friendship != null) WeeklyGiftReset(doc, friendship, week);
                if (friendship != null && (friendship.LastGiftDay == doc.GameDay ||
                    (!birthday && friendship.GiftWeek == week && friendship.GiftsThisWeek >= 2)))
                    return "Bạn đã tặng đủ quà cho người này rồi.";
                stack.Amount--;
                if (stack.Amount == 0) doc.Inventory.Remove(stack);
                if (friendship == null)
                {
                    friendship = new NpcFriendship { UserId = userId.Value,
                        NpcName = input.NpcName };
                    db.NpcFriendships.Add(friendship);
                }
                var reaction = NpcGiftTastes.React(input.NpcName!, item, doc.GameDay);
                friendship.Points = Math.Clamp(friendship.Points + reaction.Points, 0, 2500);
                doc.GiftReaction = reaction;
                doc.Progress.FriendshipPoints[input.NpcName!] = friendship.Points;
                friendship.LastGiftDay = doc.GameDay;
                friendship.GiftsThisWeek = friendship.GiftWeek == week
                    ? friendship.GiftsThisWeek + 1 : 1;
                friendship.GiftWeek = week;
                return null;
            });
        });
    }

    /// <summary>
    /// Farmer.resetFriendshipsForNewDay: when a new gift week (Sunday start) has begun since the last
    /// gift, a villager who got two gifts that week gains 10 points and the count goes back to 0.
    /// The count is cleared with the bonus, so it is paid once however (and whenever) days pass.
    /// </summary>
    private static void WeeklyGiftReset(StateDocument doc, NpcFriendship friendship, int week)
    {
        if (friendship.GiftWeek == week || friendship.GiftsThisWeek == 0) return;
        if (friendship.GiftsThisWeek >= 2)
        {
            friendship.Points = Math.Clamp(friendship.Points + 10, 0, 2500);
            doc.Progress.FriendshipPoints[friendship.NpcName] = friendship.Points;
        }
        friendship.GiftsThisWeek = 0;
    }

    /// <summary>The morning's weekly gift reset for every villager (see WeeklyGiftReset).</summary>
    private static void WeeklyGiftMorning(StateDocument doc, GameDb db, int day)
    {
        int week = day / 7;
        foreach (var friendship in db.NpcFriendships.Where(f => f.UserId == doc.UserId && f.GiftsThisWeek > 0 && f.GiftWeek != week))
            WeeklyGiftReset(doc, friendship, week);
    }
}
