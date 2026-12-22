/// <summary>
/// The special-orders board in Town (Menus/SpecialOrdersBoard.cs), the drop boxes (Menus/QuestContainerMenu.cs), handing an
/// order's item to its villager, the Lost and Found box and what an order pays.
/// </summary>
public static partial class GameStateEndpoints
{
    // Town map action "SpecialOrders", tiles (61-63, 93).
    private const int OrdersBoardX = 62, OrdersBoardY = 93;
    // ManorHouse "LostAndFound".
    private const int LostAndFoundX = 4, LostAndFoundY = 5;

    private static void MapSpecialOrders(WebApplication app)
    {
        app.MapPost("/api/game/orders/accept", async (HttpRequest request, OrderRequest input, GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc => AcceptOrder(doc, input.Order, catalog)));
        app.MapPost("/api/game/orders/box", async (HttpRequest request, DropBoxRequest input, GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc => UseDropBox(doc, input, catalog)));
        app.MapPost("/api/game/orders/deliver", async (HttpRequest request, QuestTurnInRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => DeliverForOrder(doc, input)));
        app.MapPost("/api/game/orders/returned", async (HttpRequest request, DropBoxRequest input, GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "ManorHouse", LostAndFoundX, LostAndFoundY, 3f)) return "Hãy lại gần hơn.";
                var returned = OrdersOf(doc).Returned;
                return TakeFromBox(doc, returned, input.Slot, int.MaxValue, catalog);
            }));
        app.MapPost("/api/game/quests/arrive", async (HttpRequest request, QuestArrivalRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => ArriveForQuest(doc, input.Location)));
        app.MapPost("/api/game/quests/qi", async (HttpRequest request, QuestTurnInRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => TakeQiStep(doc, input.Npc, input.Slot)));
        app.MapPost("/api/game/quests/letter", async (HttpRequest request, QuestRequest input, GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc => ReadQuestLetter(doc, input.Quest, catalog)));
    }

    private static SpecialOrderState OrdersOf(StateDocument doc) => doc.Progress.SpecialOrders ??= new();

    /// <summary>The week's two offers: written on Monday, or the first time the board matters on an old save.</summary>
    private static void EnsureOrderOffers(StateDocument doc, IItemCatalog catalog)
    {
        var state = OrdersOf(doc);
        int monday = doc.GameDay - (doc.GameDay - 1) % 7;
        if (state.OfferDay == monday) return;
        state.OfferDay = monday;
        state.Accepted = false;
        state.Offers = SpecialOrders.Offer(state, QuestJournal.SeedFor(doc.UserId), monday, order => OrderAllowed(doc, order), index =>
            catalog.TryGet(OrderItemId(index, catalog), out var item) ? SalePrice(doc, item, catalog) : DailyQuestGenerator.PriceOf(index));
    }

    /// <summary>
    /// RequiredTags: Emily asks once her sewing machine can be used. Event 992559 is not in this game, so the cloth that
    /// brings it (mail "clothFound") stands in for it.
    /// </summary>
    private static bool OrderAllowed(StateDocument doc, OrderInfo order) =>
        order.Key != "Emily" || doc.Progress.Milestones.MailReceived(SpecialOrders.ClothFound, doc.GameDay);

    private static string OrderItemId(int index, IItemCatalog catalog) =>
        catalog.TryGet("fish_" + index, out _) ? "fish_" + index : ObjectItemIds.ForIndex(index);

    private static string? AcceptOrder(StateDocument doc, string? key, IItemCatalog catalog)
    {
        if (doc.GameDay < SpecialOrders.BoardUnlockDay) return "Bảng đơn đặt hàng chưa được dựng.";
        if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "Town", OrdersBoardX, OrdersBoardY, 4f)) return "Hãy đứng trước bảng đơn đặt hàng.";
        EnsureOrderOffers(doc, catalog);
        var state = OrdersOf(doc);
        if (state.Accepted) return "Tuần này bạn đã nhận một đơn rồi.";
        var order = state.Offers.Find(offer => offer.Key == key);
        if (order == null || state.Active.Any(active => active.Key == key)) return "Không có đơn này.";
        state.Accepted = true;
        state.Active.Add(new SpecialOrder
        {
            Key = order.Key, Choice = order.Choice, Item = order.Item, Money = order.Money, DueDay = order.DueDay,
            AcceptedDay = doc.GameDay, Counts = new int[order.Counts.Length]
        });
        WorldAnnouncements.Post($"{FarmerNameOf(doc)} đã nhận đơn đặt hàng của [npc:{SpecialOrders.All[order.Key].Requester}].");
        return null;
    }

    /// <summary>
    /// QuestContainerMenu: "place" puts from a bag slot what the order still lacks, "take" brings a stack back, and
    /// "confirm" (the menu closing) ends a full one. What is inside stays inside when the menu closes.
    /// </summary>
    private static string? UseDropBox(StateDocument doc, DropBoxRequest input, IItemCatalog catalog)
    {
        if (input.Box == null || !SpecialOrders.Boxes.TryGetValue(input.Box, out var box)) return "Không có hộp này.";
        if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, box.Location, box.X, box.Y, 4f)) return "Hãy lại gần hơn.";
        var order = OrdersOf(doc).Active.Find(order => !order.Complete && SpecialOrders.All.TryGetValue(order.Key, out var info) &&
            info.Objectives.Any(objective => objective.Box == input.Box));
        if (order == null) return "Hiện không cần bỏ gì vào đây.";
        var rules = SpecialOrders.All[order.Key];
        switch (input.Action)
        {
            case "place":
                var stack = doc.Inventory.Find(stack => stack.Slot == input.Slot && stack.Amount > 0);
                if (stack == null) return "Ô này không có gì.";
                int wanted = 0;
                for (int i = 0; i < rules.Objectives.Length; i++)
                    if (rules.Objectives[i].Goal == OrderGoal.Donate && rules.Objectives[i].Accepts(order, stack.ItemId))
                        wanted += rules.Objectives[i].Count - order.Counts[i];
                int placed = Math.Min(Math.Min(wanted, stack.Amount), Math.Max(1, input.Amount));
                if (placed <= 0) return "Không cần thêm món này.";
                int max = catalog.TryGet(stack.ItemId, out var item) ? item.MaxStack : 999;
                if (!CanAdd(order.Donated, stack.ItemId, placed, max, rules.BoxSlots)) return "Hộp đã đầy.";
                Add(order.Donated, stack.ItemId, placed, max, rules.BoxSlots);
                stack.Amount -= placed;
                if (stack.Amount == 0) doc.Inventory.Remove(stack);
                break;
            case "take":
                if (TakeFromBox(doc, order.Donated, input.Slot, Math.Max(1, input.Amount), catalog) is string error) return error;
                break;
            case "confirm":
                SpecialOrders.CountDonations(order);
                order.Confirmed = rules.Objectives.Select((objective, i) => objective.Goal != OrderGoal.Donate || order.Counts[i] >= objective.Count).All(full => full);
                SpecialOrders.CheckCompletion(doc.Progress, order);
                return null;
            default:
                return "Hành động không hợp lệ.";
        }
        SpecialOrders.CountDonations(order);
        return null;
    }

    private static string? TakeFromBox(StateDocument doc, List<StackEntry> box, int slot, int amount, IItemCatalog catalog)
    {
        var stack = box.Find(stack => stack.Slot == slot && stack.Amount > 0);
        if (stack == null) return "Ô này không có gì.";
        int max = catalog.TryGet(stack.ItemId, out var item) ? item.MaxStack : 999;
        int taken = Math.Min(amount, stack.Amount);
        while (taken > 0 && !CanAdd(doc.Inventory, stack.ItemId, taken, max, doc.BagSize)) taken--;
        if (taken == 0) return GameErrors.BagFull;
        Add(doc.Inventory, stack.ItemId, taken, max, doc.BagSize);
        stack.Amount -= taken;
        if (stack.Amount == 0) box.Remove(stack);
        return null;
    }

    /// <summary>
    /// NPC.tryToReceiveActiveObject asks the special orders first (DeliverObjective.OnItemDelivered): the held stack must hold
    /// everything the objective still lacks.
    /// </summary>
    private static string? DeliverForOrder(StateDocument doc, QuestTurnInRequest input)
    {
        if (string.IsNullOrWhiteSpace(input.Npc) || !NpcGiftTastes.IsKnownNpc(input.Npc)) return "Nhân vật không hợp lệ.";
        if (NpcWhereabouts.AbsenceReason(doc.UserId, doc.GameDay, input.Npc) is string away) return away;
        var held = doc.Inventory.Find(stack => stack.Slot == input.Slot && stack.Amount > 0);
        foreach (var order in OrdersOf(doc).Active)
        {
            if (held == null || order.Complete || !SpecialOrders.All.TryGetValue(order.Key, out var info)) continue;
            for (int i = 0; i < info.Objectives.Length; i++)
            {
                var objective = info.Objectives[i];
                int missing = objective.Count - order.Counts[i];
                if (objective.Goal != OrderGoal.Deliver || objective.Npc != input.Npc || missing <= 0 || held.Amount < missing ||
                    !objective.Accepts(order, held.ItemId)) continue;
                order.Donated.Add(new StackEntry { Slot = order.Donated.Count, ItemId = held.ItemId, Amount = missing });
                held.Amount -= missing;
                if (held.Amount == 0) doc.Inventory.Remove(held);
                order.Counts[i] += missing;
                Meet(doc, input.Npc);
                SpecialOrders.CheckCompletion(doc.Progress, order);
                return null;
            }
        }
        return "Người này không cần món đó.";
    }

    /// <summary>
    /// SpecialOrder.Update once an order is complete: Stats.QuestsCompleted, then every reward but the gold, which waits
    /// in the journal (all orders here pay gold, so each stays until it is taken).
    /// </summary>
    private static void GiveOrderRewards(StateDocument doc, GameDb db)
    {
        foreach (var order in doc.Progress.SpecialOrders?.Active.Where(order => order.Complete && !order.Rewarded).ToArray() ?? [])
        {
            order.Rewarded = true;
            var info = SpecialOrders.All[order.Key];
            doc.Progress.HelpWantedCompleted++;
            WorldAnnouncements.Post($"{FarmerNameOf(doc)} đã hoàn thành đơn đặt hàng của [npc:{info.Requester}].");
            if (info.Friendship > 0) AdjustFriendship(doc, db, info.Requester, info.Friendship);
            string mail = info.Mail;
            var milestones = doc.Progress.Milestones;
            if (mail == "ClintReward" && milestones.MailReceived(mail, doc.GameDay))
            {
                // MailReward: Clint's second letter comes again every time.
                mail = "ClintReward2";
                milestones.Seen.Remove(mail);
                doc.Progress.StoryQuests?.LettersRead.Remove(mail);
            }
            if (mail.Length > 0) milestones.MailForTomorrow(mail, doc.GameDay);
        }
    }

    /// <summary>
    /// Game1._newDayAfterFade: new offers on days 1, 8, 15 and 22, then the orders whose time is up fail, then
    /// itemsToRemoveOvernight and mailToRemoveOvernight.
    /// </summary>
    private static void SpecialOrdersMorning(StateDocument doc, IItemCatalog catalog)
    {
        EnsureOrderOffers(doc, catalog);
        SpecialOrders.Expire(doc.Progress, doc.GameDay);
        var state = OrdersOf(doc);
        foreach (int index in state.RemoveTonight)
        {
            bool Gone(StackEntry stack) => ShippingRules.IndexOf(stack.ItemId) == index;
            doc.Inventory.RemoveAll(Gone);
            foreach (var chest in doc.Chests) chest.Slots.RemoveAll(Gone);
            state.Returned.RemoveAll(Gone);
            doc.Progress.FruitTreeDrops.RemoveAll(drop => ShippingRules.IndexOf(drop.ItemId) == index);
            string flag = index == SpecialOrders.Ectoplasm ? SpecialOrders.EctoplasmDrop : SpecialOrders.PrismaticJellyDrop;
            doc.Progress.Milestones.Seen.Remove(flag);
            doc.Progress.Milestones.MailDays.Remove(flag);
        }
        state.RemoveTonight.Clear();
    }

    private static SpecialOrdersStatus OrderStatusFor(StateDocument doc, IItemCatalog catalog)
    {
        EnsureOrderOffers(doc, catalog);
        var state = OrdersOf(doc);
        SpecialOrderStatus Of(SpecialOrder order)
        {
            var info = SpecialOrders.All[order.Key];
            return new(order.AcceptedDay > 0 ? "order/" + order.Id : "", order.Key, info.Requester,
                order.Item >= 0 ? OrderItemId(order.Item, catalog) : "", order.Choice, order.Money,
                order.Complete ? 0 : order.DueDay - doc.GameDay, order.AcceptedDay, order.Complete,
                info.Objectives.Select((objective, i) => new OrderObjectiveStatus(objective.Goal.ToString(), order.Counts[i], objective.Count,
                    objective.Box ?? "", objective.Npc ?? "")).ToArray(),
                order.Donated.ToArray(), info.BoxSlots);
        }
        bool open = doc.GameDay >= SpecialOrders.BoardUnlockDay;
        return new(open, state.Accepted, open ? state.Offers.Select(Of).ToArray() : [],
            state.Active.Where(order => SpecialOrders.All.ContainsKey(order.Key)).Select(Of).ToArray(), state.Returned.ToArray(),
            state.ReturnedDay == doc.GameDay && state.Returned.Count > 0,
            BoxItems(doc, state));
    }

    /// <summary>
    /// HighlightAcceptableItems: the bag slots each running order's drop box would take something from, and those the villager
    /// of a DeliverObjective would take.
    /// </summary>
    private static DropBoxItems[] BoxItems(StateDocument doc, SpecialOrderState state) => state.Active.Where(order => !order.Complete)
        .SelectMany(order => SpecialOrders.All.TryGetValue(order.Key, out var info)
            ? info.Objectives.Select((objective, i) => (order, objective, i)) : [])
        .Where(entry => entry.objective.Goal is OrderGoal.Donate or OrderGoal.Deliver)
        .Select(entry => new DropBoxItems(entry.objective.Box ?? entry.objective.Npc!, entry.order.Counts[entry.i] >= entry.objective.Count ? []
            : doc.Inventory.Where(stack => entry.objective.Accepts(entry.order, stack.ItemId)).Select(stack => stack.Slot).ToArray())).ToArray();
}

public sealed record OrderRequest(Guid RequestId, string? Order);
public sealed record DropBoxRequest(Guid RequestId, string? Box, string? Action, int Slot, int Amount = int.MaxValue);
public sealed record QuestArrivalRequest(Guid RequestId, string? Location);
public sealed record OrderObjectiveStatus(string Goal, int Count, int Max, string Box, string Npc);
public sealed record SpecialOrderStatus(string Id, string Key, string Requester, string Item, int Choice, int Money, int DaysLeft,
    int AcceptedDay, bool Complete, OrderObjectiveStatus[] Objectives, StackEntry[] Donated, int BoxSlots);
public sealed record DropBoxItems(string Box, int[] Slots);
/// <summary>The board (from DaysPlayed 58), the running orders and the Lost and Found box.</summary>
public sealed record SpecialOrdersStatus(bool Unlocked, bool Accepted, SpecialOrderStatus[] Offers, SpecialOrderStatus[] Active,
    StackEntry[] Returned, bool NewReturned, DropBoxItems[] BoxItems);
