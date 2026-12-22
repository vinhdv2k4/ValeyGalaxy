/// <summary>A special order offered on the board or taken from it.</summary>
public sealed class SpecialOrder
{
    /// <summary>Data/SpecialOrders key ("Willy", "Demetrius2").</summary>
    public string Key { get; set; } = "";
    /// <summary>selectedRandomElements: which of the order's choices was rolled (Clint's monsters, Robin's resource).</summary>
    public int Choice { get; set; }
    /// <summary>preSelectedItems: the object index picked for it (Lewis's crop, Demetrius's fish), or -1.</summary>
    public int Item { get; set; } = -1;
    /// <summary>MoneyReward: the gold promised, worked out when the order was written.</summary>
    public int Money { get; set; }
    /// <summary>The first morning it is too late (dueDate).</summary>
    public int DueDay { get; set; }
    public int AcceptedDay { get; set; }
    /// <summary>OrderObjective.currentCount of each objective.</summary>
    public int[] Counts { get; set; } = [];
    /// <summary>What lies in the drop box, or was handed over: given back when the order fails.</summary>
    public List<StackEntry> Donated { get; set; } = new();
    /// <summary>DonateObjective.confirmed: the drop box was closed with everything in it.</summary>
    public bool Confirmed { get; set; }
    /// <summary>QuestState.Complete; it stays in the journal until its gold is taken.</summary>
    public bool Complete { get; set; }
    /// <summary>The rewards but the gold were given (SpecialOrder.Update, unclaimedRewards).</summary>
    public bool Rewarded { get; set; }

    public string Id => Key + "/" + AcceptedDay;
}

/// <summary>FarmerTeam's special orders, for the one farmer of the save. Null on saves from before them.</summary>
public sealed class SpecialOrderState
{
    /// <summary>The Monday the offers were written on.</summary>
    public int OfferDay { get; set; }
    public List<SpecialOrder> Offers { get; set; } = new();
    /// <summary>acceptedSpecialOrderTypes: one of the two was taken this week.</summary>
    public bool Accepted { get; set; }
    public List<SpecialOrder> Active { get; set; } = new();
    public HashSet<string> Completed { get; set; } = new(StringComparer.Ordinal);
    /// <summary>returnedDonations: waiting in the Lost and Found box of the Mayor's manor.</summary>
    public List<StackEntry> Returned { get; set; } = new();
    /// <summary>The morning newLostAndFoundItems was announced.</summary>
    public int ReturnedDay { get; set; }
    /// <summary>itemsToRemoveOvernight: object indices that vanish from everywhere tonight.</summary>
    public HashSet<int> RemoveTonight { get; set; } = new();
}

public enum OrderGoal { Collect, Donate, Deliver, Fish, Ship, Slay }

/// <summary>An OrderObjective: what counts, how many, and where it goes.</summary>
public sealed record OrderObjective(OrderGoal Goal, int Count, Func<SpecialOrder, string, bool> Accepts,
    string? Npc = null, string? Box = null);

/// <summary>
/// Data/SpecialOrders entry. The original file is stripped in this repository: the keys, texts, counts, terms and
/// rewards come from public copies of it (see PARITY.md, section 22).
/// </summary>
public sealed record OrderInfo(string Key, string Requester, int Weeks, OrderObjective[] Objectives)
{
    public bool Repeatable { get; init; }
    /// <summary>RequiredTags "season_spring" ("spring") or "!season_winter" ("!winter").</summary>
    public string Season { get; init; } = "";
    public int Money { get; init; }
    /// <summary>MoneyReward "{Fish:Price}" with a Multiplier: gold for each point of the picked item's price.</summary>
    public int MoneyPerPrice { get; init; }
    public int Friendship { get; init; }
    /// <summary>MailReward: sent for tomorrow.</summary>
    public string Mail { get; init; } = "";
    /// <summary>Values of its RandomizedElement: how many choices, or the items each season picks from.</summary>
    public int Choices { get; init; }
    public Dictionary<string, int[]>? Items { get; init; }
    /// <summary>GetMinimumDropBoxCapacity.</summary>
    public int BoxSlots { get; init; } = 9;
    /// <summary>ItemToRemoveOnEnd and MailToRemoveOnEnd.</summary>
    public int RemoveItem { get; init; } = -1;
    public string RemoveMail { get; init; } = "";
}

/// <summary>A drop box (the map action "DropBox name"): where it stands.</summary>
public sealed record DropBox(string Location, int X, int Y);

/// <summary>SpecialOrder.cs without the farmer: which orders exist, what is offered, what counts.</summary>
public static class SpecialOrders
{
    /// <summary>IsSpecialOrdersBoardUnlocked: Stats.DaysPlayed 58, the second day of fall.</summary>
    public const int BoardUnlockDay = 58;
    public const int Ectoplasm = 875, PrismaticJelly = 876, BoneFragment = 881, Cloth = 428;
    public const string EctoplasmDrop = "ectoplasmDrop", PrismaticJellyDrop = "prismaticJellyDrop", ClothFound = "clothFound",
        GuntherBones = "guntherBones";

    /// <summary>The boxes as the maps place them (Beach, Railroad and the shops: Buildings layer, first tile).</summary>
    public static readonly IReadOnlyDictionary<string, DropBox> Boxes = new Dictionary<string, DropBox>(StringComparer.Ordinal)
    {
        ["GuntherBox"] = new("ArchaeologyHouse", 6, 9), ["WillyBarrel"] = new("Beach", 37, 33),
        ["EvelynKitchen"] = new("JoshHouse", 3, 16), ["Dumpster"] = new("Railroad", 28, 36),
        ["GusFridge"] = new("Saloon", 18, 16), ["RobinWood"] = new("ScienceHouse", 10, 19),
        ["PierreBox"] = new("SeedShop", 18, 28), ["PamKitchen"] = new("Trailer", 10, 6)
    };

    private static readonly int[] RiverFish = [132, 137, 138, 139, 140, 141, 143, 144, 145, 699, 702, 704, 706, 707],
        LakeFish = [136, 138, 140, 141, 142, 269, 698, 700, 702, 707],
        OceanFish = [128, 129, 130, 131, 146, 147, 148, 149, 150, 151, 154, 155, 267, 701, 705, 708];
    // Clint's choices: the monsters whose name contains it (SlayObjective.TargetName).
    private static readonly string[] CavePatrol = ["Bat", "Dust Spirit", "Skeleton", "Grub"];

    private static readonly OrderInfo[] Orders =
    [
        new("Willy", "Willy", 1, Gather(100, Index(684), "WillyBarrel")) { Money = 3000, Mail = "willyBugWadCutscene" },
        new("Pam", "Pam", 2, [new(OrderGoal.Donate, 12, IsPotatoJuice, Box: "PamKitchen")])
            { Season = "spring", Money = 3000, Friendship = 250, Mail = "pamNewChannel" },
        new("Pierre", "Pierre", 4, Gather(25, (_, id) => Category(id) == -75 && RecipeIngredients.Quality(id) >= 2, "PierreBox"))
            { Money = 2500, Mail = "MSB_Pierre", BoxSlots = 24 },
        // Event 1053978 (the new bed) follows it; its flag puts the bed on sale.
        new("Robin", "Robin", 1, Gather(80, Index(709), "RobinWood")) { Money = 2000, Friendship = 250, Mail = RobinBed },
        new("Emily", "Emily", 1, new[] { 64, 68, 60, 70, 66 }.Select(gem => new OrderObjective(OrderGoal.Deliver, 1, Index(gem), "Emily")).ToArray())
            { Money = 1000, Friendship = 250, Mail = "emilyStones" },
        new("Demetrius", "Demetrius", 1, [new(OrderGoal.Fish, 10, IsPicked)])
        {
            Repeatable = true, MoneyPerPrice = 10, Mail = "DemetriusReward",
            Items = new()
            {
                ["spring"] = [267, 708, 136, 131, 145], ["summer"] = [704, 138, 146, 701, 130],
                ["fall"] = [705, 269, 139, 699], ["winter"] = [707, 141, 151]
            }
        },
        new("Demetrius2", "Demetrius", 1, [new(OrderGoal.Fish, 20, (order, id) =>
                (order.Choice == 0 ? RiverFish : order.Choice == 1 ? OceanFish : LakeFish).Contains(ShippingRules.IndexOf(id)))])
            { Repeatable = true, Choices = 3, Money = 1500, Mail = "DemetriusReward" },
        new("Gus", "Gus", 2, Gather(24, (_, id) => Category(id) == -5, "GusFridge"))
            { Repeatable = true, Money = 3000, Mail = "gusGiantOmelet", BoxSlots = 24 },
        new("Lewis", "Lewis", 4, [new(OrderGoal.Collect, 100, IsPicked), new(OrderGoal.Ship, 100, IsPicked)])
        {
            Season = "!winter", Repeatable = true, MoneyPerPrice = 50, Mail = "MSB_Lewis",
            Items = new()
            {
                ["spring"] = [190, 248, 188, 192], ["summer"] = [258, 260, 254, 264, 256, 262],
                ["fall"] = [300, 274, 278, 282, 272, 398, 276, 280]
            }
        },
        new("Wizard", "Wizard", 1, [new(OrderGoal.Deliver, 1, Index(Ectoplasm), "Wizard")])
            { Money = 2500, Mail = "WizardReward2", RemoveItem = Ectoplasm, RemoveMail = EctoplasmDrop },
        new("Clint", "Clint", 1, [new(OrderGoal.Slay, 50, (order, name) =>
                name.Contains(CavePatrol[Math.Clamp(order.Choice, 0, CavePatrol.Length - 1)], StringComparison.Ordinal))])
            { Repeatable = true, Choices = CavePatrol.Length, Money = 6000, Mail = "ClintReward" },
        new("Linus", "Linus", 1, Gather(20, (_, id) => ShippingRules.IndexOf(id) is >= 168 and <= 172, "Dumpster"))
            { Money = 500, Friendship = 250, Mail = "linusTrashCleanup" },
        new("Evelyn", "Evelyn", 4, Gather(12, Index(20), "EvelynKitchen")) { Season = "spring", Money = 2000, Mail = "georgeGifts" },
        new("Wizard2", "Wizard", 1, [new(OrderGoal.Slay, 1, (_, name) => name == PrismaticSlime), new(OrderGoal.Deliver, 1, Index(PrismaticJelly), "Wizard")])
            { Money = 5000, Mail = "WizardReward", RemoveItem = PrismaticJelly, RemoveMail = PrismaticJellyDrop },
        new("Robin2", "Robin", 1, [new(OrderGoal.Collect, 1000, (order, id) => ShippingRules.IndexOf(id) == (order.Choice == 0 ? 388 : 390))])
            { Repeatable = true, Choices = 2, Money = 2500, Mail = "robinResource" },
        new("Gunther", "Gunther", 1, Gather(100, (_, id) => ShippingRules.IndexOf(id) is BoneFragment or >= 579 and <= 589 or >= 820 and <= 828, "GuntherBox"))
            { Money = 3500, Mail = GuntherBones, BoxSlots = 24 }
    ];

    public const string RobinBed = "1053978", PrismaticSlime = "Prismatic Slime";

    public static readonly IReadOnlyDictionary<string, OrderInfo> All = Orders.ToDictionary(order => order.Key, StringComparer.Ordinal);

    // The Collect objective most orders have, and the Donate one for the same items.
    private static OrderObjective[] Gather(int count, Func<SpecialOrder, string, bool> accepts, string box) =>
        [new(OrderGoal.Collect, count, accepts), new(OrderGoal.Donate, count, accepts, Box: box)];

    private static Func<SpecialOrder, string, bool> Index(int index) => (_, id) => ShippingRules.IndexOf(id) == index;
    private static bool IsPicked(SpecialOrder order, string id) => ShippingRules.IndexOf(id) == order.Item;
    private static int Category(string id) => GameObjectData.TryGet(ShippingRules.IndexOf(id), out var info) ? info.Category : 0;

    /// <summary>preserve_sheet_index_192 on a Juice (350): "object_350#potato".</summary>
    private static bool IsPotatoJuice(SpecialOrder order, string id)
    {
        int split = id.IndexOf('#');
        return split > 0 && ShippingRules.IndexOf(id) == 350 && ShippingRules.IndexOf(id[(split + 1)..]) == 192;
    }

    public static bool InSeason(OrderInfo order, string season) =>
        order.Season.Length == 0 || (order.Season[0] == '!' ? order.Season[1..] != season : order.Season == season);

    /// <summary>
    /// UpdateAvailableSpecialOrders: two of the orders that fit the season, are not running and, unless repeatable, not
    /// done; those never done come first. Rolled with Random(uniqueID + DaysPlayed * 1.3).
    /// </summary>
    public static List<SpecialOrder> Offer(SpecialOrderState state, int seed, int day, Func<OrderInfo, bool> allowed, Func<int, int> priceOf)
    {
        var date = new DailyEvents.FarmDate(day);
        var open = Orders.Where(order => (order.Repeatable || !state.Completed.Contains(order.Key)) &&
            !(date.DayOfSeason >= 16 && order.Weeks == 4) && InSeason(order, date.Season) && allowed(order) &&
            state.Active.All(active => active.Key != order.Key)).ToList();
        var random = new Random(unchecked(seed + (int)(day * 1.3f)));
        var fresh = open.Where(order => !state.Completed.Contains(order.Key)).ToList();
        var offers = new List<SpecialOrder>();
        for (int i = 0; i < 2; i++)
        {
            if (fresh.Count == 0)
            {
                if (open.Count == 0) break;
                fresh = open.ToList();
            }
            var order = fresh[random.Next(fresh.Count)];
            offers.Add(Write(order, random.Next(), day, priceOf));
            fresh.Remove(order);
            open.Remove(order);
        }
        return offers;
    }

    /// <summary>GetSpecialOrder: rolls the order's own choices from its seed, the gold and the term (SetDuration).</summary>
    public static SpecialOrder Write(OrderInfo info, int seed, int day, Func<int, int> priceOf)
    {
        var random = new Random(seed);
        var date = new DailyEvents.FarmDate(day);
        var order = new SpecialOrder { Key = info.Key, Counts = new int[info.Objectives.Length] };
        if (info.Choices > 0) order.Choice = random.Next(info.Choices);
        if (info.Items != null && info.Items.TryGetValue(date.Season, out var items))
        {
            random.Next(1); // the one value whose season tag fits, then the item it names
            order.Item = items[random.Next(items.Length)];
        }
        order.Money = info.Money + info.MoneyPerPrice * (order.Item >= 0 ? priceOf(order.Item) : 0);
        int start = info.Weeks == 4 ? day - date.DayOfSeason + 1 : day - (date.DayOfSeason - 1) % 7;
        order.DueDay = start + info.Weeks * 7;
        return order;
    }

    public static SpecialOrder? Running(PlayerProgress progress, string key) =>
        progress.SpecialOrders?.Active.Find(order => order.Key == key && !order.Complete);

    /// <summary>OrderObjective.IncrementCount for every running order with such an objective, then CheckCompletion.</summary>
    public static void Count(PlayerProgress progress, OrderGoal goal, string id, long amount)
    {
        if (progress.SpecialOrders == null || amount <= 0) return;
        foreach (var order in progress.SpecialOrders.Active)
        {
            if (order.Complete || !All.TryGetValue(order.Key, out var info)) continue;
            for (int i = 0; i < info.Objectives.Length; i++)
                if (info.Objectives[i].Goal == goal && info.Objectives[i].Accepts(order, id))
                    order.Counts[i] = (int)Math.Min(info.Objectives[i].Count, order.Counts[i] + amount);
            CheckCompletion(progress, order);
        }
    }

    /// <summary>UpdateDonationCounts: what the drop box holds of each thing asked for.</summary>
    public static void CountDonations(SpecialOrder order)
    {
        var objectives = All[order.Key].Objectives;
        for (int i = 0; i < objectives.Length; i++)
            if (objectives[i].Goal == OrderGoal.Donate)
                order.Counts[i] = order.Donated.Where(stack => objectives[i].Accepts(order, stack.ItemId)).Sum(stack => stack.Amount);
    }

    /// <summary>
    /// SpecialOrder.CheckCompletion: every objective met; a drop box's only once it was closed full (CanComplete).
    /// </summary>
    public static bool CheckCompletion(PlayerProgress progress, SpecialOrder order)
    {
        if (order.Complete || !All.TryGetValue(order.Key, out var info)) return false;
        for (int i = 0; i < info.Objectives.Length; i++)
            if (order.Counts[i] < info.Objectives[i].Count || info.Objectives[i].Goal == OrderGoal.Donate && !order.Confirmed) return false;
        order.Complete = true;
        progress.SpecialOrders!.Completed.Add(order.Key);
        EndOrder(progress, info);
        return true;
    }

    /// <summary>HostHandleQuestEnd: the order's own item and its flag go tonight.</summary>
    private static void EndOrder(PlayerProgress progress, OrderInfo info)
    {
        if (info.RemoveItem >= 0) progress.SpecialOrders!.RemoveTonight.Add(info.RemoveItem);
    }

    /// <summary>OnFail for every order whose time is up: what was given goes to the Lost and Found box.</summary>
    public static void Expire(PlayerProgress progress, int day)
    {
        var state = progress.SpecialOrders;
        if (state == null) return;
        foreach (var order in state.Active.Where(order => !order.Complete && order.DueDay <= day).ToArray())
        {
            state.Active.Remove(order);
            if (order.Donated.Count > 0) state.ReturnedDay = day;
            foreach (var stack in order.Donated)
                state.Returned.Add(new StackEntry { Slot = 0, ItemId = stack.ItemId, Amount = stack.Amount });
            if (All.TryGetValue(order.Key, out var info)) EndOrder(progress, info);
        }
        for (int i = 0; i < state.Returned.Count; i++) state.Returned[i].Slot = i;
    }
}
