/// <summary>
/// The Joja route (Locations/JojaMart.signUpForJoja and Menus/JojaCDMenu): a 5,000g membership at
/// Morris's desk replaces the Junimo bundles with the Community Development form, whose five projects
/// each finish one room for gold, one a day. With all five bought, Morris's ceremony turns the center
/// into a Joja warehouse, and he offers a movie theater in its place.
/// </summary>
public static partial class GameStateEndpoints
{
    internal const string JojaMemberFlag = "JojaMember";
    internal const string JojaOpeningId = "joja_opening";
    internal const string JojaGreetingFlag = "JojaGreeting";
    internal const string MovieTheaterFlag = "ccMovieTheater", JojaTheaterFlag = "ccMovieTheaterJoja";
    private const long JojaMembershipPrice = 5000, MovieTheaterPrice = 500_000;
    private const int JojaDeskX = 21, JojaDeskY = 25;

    // JojaCDMenu buttons 0-4: Bus (vault), Minecarts (boiler), Bridge (crafts), Greenhouse (pantry), Panning (fish).
    private static readonly (string Room, long Price)[] JojaProjects =
        [("vault", 40000), ("boiler", 15000), ("crafts", 25000), ("pantry", 35000), ("fish", 20000)];

    /// <summary>hasOrWillReceiveMail("JojaMember"): from the moment the farmer signs up.</summary>
    private static bool IsJojaMember(StateDocument doc) => doc.Progress.Milestones.Seen.Contains(JojaMemberFlag);

    /// <summary>mailReceived "JojaMember": the morning after, when the center has become Joja's.</summary>
    private static bool JojaMemberArrived(StateDocument doc) => doc.Progress.Milestones.MailReceived(JojaMemberFlag, doc.GameDay);

    private static bool AllJojaProjectsDone(StateDocument doc) =>
        JojaProjects.All(project => doc.Progress.Milestones.Rooms.Contains(project.Room));

    /// <summary>mailForTomorrow "joja" + room: Joja's workers are out for the last order tonight.</summary>
    private static bool JojaOrderPending(StateDocument doc) => JojaProjects.Any(project =>
        doc.Progress.Milestones.Seen.Contains("joja_" + project.Room) &&
        doc.Progress.Milestones.RoomDays.GetValueOrDefault(project.Room) == doc.GameDay);

    private static void MapJojaRoute(WebApplication app)
    {
        void Map(string action, Func<StateDocument, JojaRequest, string?> act) =>
            app.MapPost("/api/game/joja/" + action, async (HttpRequest request, JojaRequest input, GameDb db) =>
                await Change(request, db, input.RequestId, doc => MorrisAway(doc) ?? act(doc, input)));
        Map("greet", (doc, _) => { doc.Progress.Milestones.Seen.Add(JojaGreetingFlag); return null; });
        Map("join", (doc, _) => JoinJoja(doc));
        // JojaMart.viewJojaNote: the villagers have a week of news once the form has been looked at.
        Map("form", (doc, _) =>
        {
            if (!JojaMemberArrived(doc)) return "Chỉ thành viên Joja mới dùng được phiếu này.";
            BeginTopic(doc, "joja_Begin");
            return null;
        });
        Map("project", OrderJojaProject);
        Map("theater", (doc, _) => BuyMovieTheater(doc));
        app.MapPost("/api/game/joja/cola", async (HttpRequest request, JojaRequest input, GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc => BuyJojaCola(doc, catalog)));
    }

    private const int ColaPrice = 75, ColaMachineX = 37, ColaMachineY = 17;

    /// <summary>The vending machine of the Saloon (Action "ColaMachine", answer "buyJojaCola_Yes").</summary>
    private static string? BuyJojaCola(StateDocument doc, IItemCatalog catalog)
    {
        if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "Saloon", ColaMachineX, ColaMachineY, 3f)) return "Hãy đến máy bán nước trong quán.";
        if (!catalog.TryGet(ObjectItemIds.ForIndex("167"), out var cola)) return "Joja Cola chưa được cấu hình.";
        if (doc.Money < ColaPrice) return GameErrors.NotEnoughMoney;
        if (PutInto(doc.Inventory, doc.BagSize, cola.Id, 1, cola.MaxStack) == 0 &&
            !DropHeldItem(doc, new StackEntry { Slot = -1, ItemId = cola.Id, Amount = 1 })) return GameErrors.BagFull;
        doc.Spend(ColaPrice, MoneyReason.ShopPurchase);
        return null;
    }

    private static string? MorrisAway(StateDocument doc) =>
        !WorldSessionEndpoints.IsPlayerNear(doc.UserId, "JojaMart", JojaDeskX, JojaDeskY, 3f)
            ? "Hãy đến quầy của Morris trong JojaMart." : ShopClosedReason(doc, "JojaMart");

    /// <summary>
    /// JojaMart.signUpForJoja. Morris offers it once he has been met, the farmer has seen the old center with Lewis
    /// (event 611439) and it is not restored yet (ccIsComplete). The membership begins tomorrow.
    /// </summary>
    private static string? JoinJoja(StateDocument doc)
    {
        var milestones = doc.Progress.Milestones;
        if (IsJojaMember(doc)) return null;
        if (!milestones.Seen.Contains(JojaGreetingFlag) || !doc.Progress.DailyEvents.ContainsKey("community_center"))
            return "Morris chưa mở đăng ký hội viên.";
        if (milestones.Rooms.Count >= BundleAreas.Length) return "Trung tâm Cộng đồng đã được phục hồi.";
        if (doc.Money < JojaMembershipPrice) return GameErrors.NotEnoughMoney;
        doc.Spend(JojaMembershipPrice, MoneyReason.Community);
        milestones.MailForTomorrow(JojaMemberFlag, doc.GameDay);
        return null;
    }

    /// <summary>JojaCDMenu.receiveLeftClick. The form closes after a purchase and Morris gives no other until it is done.</summary>
    private static string? OrderJojaProject(StateDocument doc, JojaRequest input)
    {
        if (!JojaMemberArrived(doc)) return "Chỉ thành viên Joja mới dùng được phiếu này.";
        if (input.Project is < 0 or >= 5) return "Dự án không hợp lệ.";
        var (room, price) = JojaProjects[input.Project];
        var milestones = doc.Progress.Milestones;
        if (milestones.Rooms.Contains(room)) return null;
        if (JojaOrderPending(doc)) return "Joja đang xử lý dự án trước. Hãy quay lại khi việc đã xong.";
        if (doc.Money < price) return GameErrors.NotEnoughMoney;
        doc.Spend(price, MoneyReason.Community);
        milestones.Rooms.Add(room);
        // Marks the room as done by Joja, so the Junimos never come to restore it.
        milestones.Seen.Add("joja_" + room);
        return null;
    }

    /// <summary>JojaMart.buyMovieTheater: offered after the warehouse ceremony (event 502261).</summary>
    private static string? BuyMovieTheater(StateDocument doc)
    {
        if (!JojaMemberArrived(doc) || !doc.Progress.Milestones.Seen.Contains(JojaOpeningId)) return "Morris chưa có dự án này.";
        if (doc.Progress.Milestones.Seen.Contains(MovieTheaterFlag)) return null;
        if (doc.Money < MovieTheaterPrice) return GameErrors.NotEnoughMoney;
        doc.Spend(MovieTheaterPrice, MoneyReason.Community);
        BuildMovieTheater(doc, joja: true);
        return null;
    }

    /// <summary>addMailForTomorrow "ccMovieTheater" (and "ccMovieTheaterJoja"): it stands the next morning.</summary>
    private static void BuildMovieTheater(StateDocument doc, bool joja)
    {
        doc.Progress.Milestones.MailForTomorrow(MovieTheaterFlag, doc.GameDay);
        if (joja) doc.Progress.Milestones.MailForTomorrow(JojaTheaterFlag, doc.GameDay);
    }
}

public sealed record JojaRequest(Guid RequestId, int Project = -1);
