using Microsoft.EntityFrameworkCore;

/// <summary>NPC friendship and gifts (NPC.tryToReceiveActiveObject, NPC.receiveGift).</summary>
public static partial class GameStateEndpoints
{
    private const int BouquetIndex = 458, WiltedBouquetIndex = 277, MermaidPendantIndex = 460,
        VoidGhostPendantIndex = 808, MovieTicketIndex = 809, MissingStocklistIndex = 897;
    // Character.doEmote rows: the heart, the angry face, the sad face.
    private const int HeartEmote = 20, AngryEmote = 12, SadEmote = 28;

    private static void MapNpcFriendships(WebApplication app)
    {
        app.MapGet("/api/game/npc/friendships", async (HttpRequest request, GameDb db) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            var rows = await db.NpcFriendships.AsNoTracking().Where(f => f.UserId == userId.Value).ToListAsync();
            var saved = await db.PlayerStates.AsNoTracking().Where(s => s.UserId == userId.Value)
                .Select(s => new { s.ProgressJson, s.GameDay }).SingleOrDefaultAsync();
            var progress = PlayerProgress.FromJson(saved?.ProgressJson);
            // Farmer.friendshipData: the villagers in the order met, also those still at 0 points.
            var friends = progress.MetNpcs.Concat(rows.Select(row => row.NpcName).Order(StringComparer.Ordinal))
                .Distinct(StringComparer.Ordinal)
                .Select(npc =>
                {
                    var row = rows.Find(f => f.NpcName == npc);
                    var (season, day) = NpcGiftTastes.BirthdayOf(npc);
                    return new NpcFriendshipDto(npc, row?.Points ?? 0, row?.LastGiftDay ?? 0, row?.GiftsThisWeek ?? 0,
                        saved != null && progress.TalkedOn.GetValueOrDefault(npc) == saved.GameDay,
                        progress.Dating.Contains(npc), season, day, GiftLog(progress, npc));
                }).ToArray();
            return Results.Ok(new NpcFriendshipListResponse(friends));
        });

        app.MapPost("/api/game/npc/gift", async (HttpRequest request, NpcGiftRequest input, GameDb db,
            IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc => GiveNpcGift(doc, db, catalog, input)));

        // NPC.getHitByPlayer: a slingshot shot that lands on a villager.
        app.MapPost("/api/game/npc/hit", async (HttpRequest request, NpcTalkRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (string.IsNullOrWhiteSpace(input.Npc) || !NpcGiftTastes.IsKnownNpc(input.Npc))
                    return "Nhân vật không hợp lệ.";
                if (NpcWhereabouts.AbsenceReason(doc.UserId, doc.GameDay, input.Npc) is string away) return away;
                AdjustFriendship(doc, db, input.Npc, -30);
                return null;
            }));
    }

    /// <summary>Farmer.onGiftGiven: the villager's taste for it is known from now on.</summary>
    private static void LogGift(StateDocument doc, string npc, ItemDefinition item)
    {
        int index = NpcGiftTastes.ObjectIndexOf(item);
        if (index >= 0) KnowTaste(doc.Progress, npc, index);
    }

    private static void KnowTaste(PlayerProgress progress, string npc, int index)
    {
        if (!progress.GiftedItems.TryGetValue(npc, out var known) || known == null) progress.GiftedItems[npc] = known = new();
        known.Add(index);
    }

    /// <summary>ProfileMenu: the objects whose taste is known, by index; the taste is worked out anew.</summary>
    private static NpcGiftLogDto[] GiftLog(PlayerProgress progress, string npc) =>
        !progress.GiftedItems.TryGetValue(npc, out var known) || known == null ? [] : known.Order()
            .Select(index => new NpcGiftLogDto(index, GameObjectData.TryGet(index.ToString(), out var info) ? info.Category : 0,
                (int)NpcGiftTastes.TasteFor(npc, index))).ToArray();

    /// <summary>NPC.tryToReceiveActiveObject with the object in the request's bag slot.</summary>
    private static string? GiveNpcGift(StateDocument doc, GameDb db, IItemCatalog catalog, NpcGiftRequest input)
    {
        string npc = input.NpcName ?? "";
        if (!NpcGiftTastes.IsKnownNpc(npc)) return "Không thể tặng quà cho người này.";
        if (NpcWhereabouts.AbsenceReason(doc.UserId, doc.GameDay, npc) is string away) return away;
        if (input.Slot < 0 || input.Slot >= doc.BagSize || string.IsNullOrWhiteSpace(input.ItemId))
            return "Ô quà tặng không hợp lệ.";
        var stack = doc.Inventory.Find(s => s.Slot == input.Slot);
        if (stack == null || stack.ItemId != input.ItemId || stack.Amount < 1 ||
            !catalog.TryGet(stack.ItemId, out var item) || !NpcGiftTastes.CanBeGiven(item))
            return "Không thể tặng món đồ này.";

        // NPC.checkAction: Krobus only introduces himself the first time, whatever is in hand.
        bool introduction = npc == "Krobus" && !HasMet(doc, db, npc);
        Meet(doc, npc);
        if (introduction)
        {
            Say("Ơ... Ngươi không sợ ta sao? Ta là Krobus. Ta vẫn sống dưới này, tránh xa con người...");
            return null;
        }

        int index = NpcGiftTastes.ObjectIndexOf(item);
        bool dating = doc.Progress.Dating.Contains(npc), datable = NpcFriendshipRules.IsDatable(npc);
        var friendship = FriendshipRow(doc, db, npc);
        int points = friendship.Points;
        string notInterested = $"{npc} có vẻ không hứng thú.";
        // Characters:MovieInvite_NoTheater: the stocklist is only Pierre's, and there is no cinema.
        if (index is MissingStocklistIndex or MovieTicketIndex) return notInterested;
        if (NpcGiftTastes.IsQuestItem(item)) return "Không thể đem món này làm quà.";
        if (index == VoidGhostPendantIndex && npc == "Krobus")
            return points < 2500 || HouseLevel(doc, doc.GameDay) < 1 ? notInterested
                : "Krobus rất cảm động, nhưng lúc này chưa thể dọn về sống chung với bạn.";
        if (index == BouquetIndex) return GiveBouquet();
        if (index == WiltedBouquetIndex) return GiveWiltedBouquet();
        if (index == MermaidPendantIndex) return Propose();

        // Two gifts a week (WorldDate.TotalSundayWeeks: the week starts on Sunday and spring 1 is a Monday)
        // unless it is a birthday, and never more than one a day.
        int week = doc.GameDay / 7;
        WeeklyGiftReset(doc, friendship, week);
        if (friendship.GiftsThisWeek >= 2 && !NpcGiftTastes.IsBirthday(npc, doc.GameDay))
            return $"Bạn đã tặng {npc} 2 món quà trong tuần này rồi.";
        if (friendship.LastGiftDay == doc.GameDay) return $"Hôm nay bạn đã tặng quà cho {npc} rồi.";
        TakeOne();
        friendship.LastGiftDay = doc.GameDay;
        friendship.GiftsThisWeek++;
        friendship.GiftWeek = week;
        LogGift(doc, npc, item);
        var reaction = NpcGiftTastes.React(npc, item, doc.GameDay);
        if (npc == "Dwarf" && !UnderstandsDwarves(doc))
            reaction = reaction with { Line = NpcFriendshipRules.ToDwarvish(reaction.Line) };
        AdjustFriendship(doc, db, npc, reaction.Points);
        StoryQuests.Complete(doc.Progress, StoryQuests.WinFriends, doc.GameDay);
        doc.GiftReaction = reaction;
        return null;

        void TakeOne()
        {
            if (--stack.Amount == 0) doc.Inventory.Remove(stack);
        }

        // An answer in the villager's own words to something that is not an ordinary gift.
        void Say(string line, int emote = 0, string? notice = null) =>
            doc.GiftReaction = new GiftReaction(npc, GiftTaste.Neutral, 0, line, false, "answer", emote, notice);

        static string Either(string first, string second) => Random.Shared.NextDouble() < 0.5 ? first : second;

        string? GiveBouquet()
        {
            if (!datable)
            {
                if (Random.Shared.NextDouble() < 0.5) return $"{npc} không muốn nhận bó hoa này.";
                Say(Either("Ơ... cảm ơn, nhưng tôi không nhận được đâu.", "Cho tôi sao? Tôi không nghĩ đó là ý hay đâu..."));
                return null;
            }
            if (dating) return $"Bạn và {npc} đang hẹn hò rồi.";
            if (points < 1000)
                Say(Either("Hả? Chúng ta còn chưa thân nhau đến thế...$s", "Ơ... Tôi còn chưa biết rõ về bạn mà.$s"));
            else if (points < 2000)
                Say(Either("Tôi... tôi chưa sẵn sàng cho chuyện này.$s", "Bạn tốt lắm, nhưng tôi cần thêm thời gian.$s"));
            else
            {
                doc.Progress.Dating.Add(npc);
                AdjustFriendship(doc, db, npc, 25);
                TakeOne();
                Say(Either("...! Bạn muốn chúng ta hẹn hò sao? Tôi cũng mong điều này lâu rồi.$l",
                    "Ôi, bó hoa đẹp quá... Tôi cũng có tình cảm với bạn.$l"), HeartEmote);
                WorldAnnouncements.Post($"{FarmerNameOf(doc)} và [npc:{npc}] đã bắt đầu hẹn hò!");
            }
            return null;
        }

        string? GiveWiltedBouquet()
        {
            if (!dating) return $"Bó hoa héo chẳng có ý nghĩa gì với {npc}.";
            TakeOne();
            doc.Progress.Dating.Remove(npc);
            friendship.Points = Math.Min(points, 1250);
            doc.Progress.FriendshipPoints[npc] = friendship.Points;
            Say(NpcGiftTastes.BreakUpLine(npc), npc switch
            {
                "Maru" or "Haley" => AngryEmote,
                "Shane" or "Alex" => 0,
                _ => SadEmote
            }, $"Bạn và {npc} đã chia tay.");
            WorldAnnouncements.Post($"{FarmerNameOf(doc)} và [npc:{npc}] đã chia tay.");
            return null;
        }

        string? Propose()
        {
            if (!datable || points < 1500)
            {
                if (Random.Shared.NextDouble() < 0.5) return $"{npc} không muốn nhận món này.";
                Say("Mặt dây chuyền nàng tiên cá sao? Tôi không thể nhận được.");
            }
            else if (points < 2500)
            {
                bool again = !doc.Progress.ProposalsRejected.Add(npc);
                AdjustFriendship(doc, db, npc, again ? -50 : -20);
                Say(again
                    ? Either("Tôi đã trả lời rồi mà. Xin đừng hỏi nữa.$s", "Lại nữa sao? Câu trả lời vẫn là không.$s")
                    : Either("Kết hôn ư? Tôi... tôi chưa sẵn sàng.$s", "Tôi quý bạn, nhưng chuyện này nhanh quá.$s"));
            }
            else if (HouseLevel(doc, doc.GameDay) < 1)
            {
                if (Random.Shared.NextDouble() < 0.5) return $"{npc} không muốn nhận món này.";
                Say("Kết hôn ư? Tôi... tôi chưa sẵn sàng.$s");
            }
            // NPC.engagementResponse: there are no weddings in this game, so the pendant is kept.
            else return $"{npc} rất cảm động, nhưng lúc này chưa thể tổ chức đám cưới.";
            return null;
        }
    }

    private static string FarmerNameOf(StateDocument doc) =>
        WorldSessionEndpoints.DisplayNameOf(doc.UserId) ?? "Một nông dân";

    private static bool UnderstandsDwarves(StateDocument doc) =>
        doc.Progress.Milestones.Seen.Contains("canUnderstandDwarves");

    /// <summary>Farmer.friendshipData has the villager: met by talking, by a gift or by an event.</summary>
    private static bool HasMet(StateDocument doc, GameDb db, string npc) =>
        NpcFriendshipRules.IsKnownFromTheStart(npc) || doc.Progress.MetNpcs.Contains(npc) ||
        doc.Progress.FriendshipPoints.ContainsKey(npc) ||
        db.NpcFriendships.Any(row => row.UserId == doc.UserId && row.NpcName == npc);

    /// <summary>NPC.checkAction: the villager enters Farmer.friendshipData at 0 points.</summary>
    private static void Meet(StateDocument doc, string npc)
    {
        if (NpcGiftTastes.IsKnownNpc(npc) && !doc.Progress.MetNpcs.Contains(npc)) doc.Progress.MetNpcs.Add(npc);
    }

    private static NpcFriendship FriendshipRow(StateDocument doc, GameDb db, string npc)
    {
        var record = db.NpcFriendships.Local.FirstOrDefault(row => row.UserId == doc.UserId && row.NpcName == npc) ??
            db.NpcFriendships.SingleOrDefault(row => row.UserId == doc.UserId && row.NpcName == npc);
        if (record != null) return record;
        record = new NpcFriendship { UserId = doc.UserId, NpcName = npc };
        db.NpcFriendships.Add(record);
        return record;
    }

    /// <summary>
    /// Farmer.changeFriendship: nothing for someone not met yet, nor good feelings from the Dwarf before
    /// the farmer understands him; otherwise between 0 and the villager's most hearts.
    /// </summary>
    private static void AdjustFriendship(StateDocument doc, GameDb db, string npc, int delta)
    {
        if (!NpcGiftTastes.IsKnownNpc(npc) || !HasMet(doc, db, npc)) return;
        if (delta > 0 && npc == "Dwarf" && !UnderstandsDwarves(doc)) return;
        var record = FriendshipRow(doc, db, npc);
        record.Points = NpcFriendshipRules.Change(record.Points, delta, npc, doc.Progress.Dating.Contains(npc));
        doc.Progress.FriendshipPoints[npc] = record.Points;
    }

    /// <summary>
    /// Farmer.resetFriendshipsForNewDay: whoever was not talked to on the day that ended likes the farmer
    /// a little less; then Farmer.updateFriendshipGifts starts a new gift week when there is one.
    /// </summary>
    private static void FriendshipMorning(StateDocument doc, GameDb db, int endedDay, int day)
    {
        foreach (var row in db.NpcFriendships.Where(f => f.UserId == doc.UserId).ToList())
        {
            if (doc.Progress.TalkedOn.GetValueOrDefault(row.NpcName) != endedDay)
            {
                row.Points = NpcFriendshipRules.AfterSilentDay(row.Points, row.NpcName,
                    doc.Progress.Dating.Contains(row.NpcName));
                doc.Progress.FriendshipPoints[row.NpcName] = row.Points;
            }
            WeeklyGiftReset(doc, row, day / 7);
        }
    }

    /// <summary>
    /// Farmer.updateFriendshipGifts: when a new gift week (Sunday start) has begun since the last gift, a
    /// villager who got two gifts that week gains 10 points and the count goes back to 0. The count is
    /// cleared with the bonus, so it is paid once however (and whenever) days pass.
    /// </summary>
    private static void WeeklyGiftReset(StateDocument doc, NpcFriendship friendship, int week)
    {
        if (friendship.GiftWeek == week || friendship.GiftsThisWeek == 0) return;
        if (friendship.GiftsThisWeek >= 2 && (friendship.NpcName != "Dwarf" || UnderstandsDwarves(doc)))
        {
            friendship.Points = NpcFriendshipRules.Change(friendship.Points, NpcFriendshipRules.WeeklyGiftBonus,
                friendship.NpcName, doc.Progress.Dating.Contains(friendship.NpcName));
            doc.Progress.FriendshipPoints[friendship.NpcName] = friendship.Points;
        }
        friendship.GiftsThisWeek = 0;
    }
}
