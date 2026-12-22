using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Morris's desk in JojaMart (Buildings action "JoinJoja" at 21, 25), after JojaMart.checkAction: he greets the farmer,
/// sells the membership, brings the Community Development form (JojaCDMenu, drawn here) and at last the movie theater.
/// His lines are those of Data/ExtraDialogue, kept in English as all villagers' are.
/// </summary>
internal sealed class JojaMorrisDesk : MonoBehaviour
{
    private const int DeskX = 21, DeskY = 25, TheaterPrice = 500_000;
    private const float Width = 1280f, Height = 576f;

    // Data/ExtraDialogue "Morris_...".
    private const string Greeting = "Welcome to JojaMart! How are you doing today?#$b#I don't believe we've met. I'm Morris, Joja Customer Satisfaction Representative.#$b#" +
        "When you decide you want to become a Joja Member, I'll be delighted to help make your transition a joyous experience.";
    private const string FirstWelcome = "Welcome to JojaMart! How are you doing today?#$b#", WeekendWelcome = "Welcome to JojaMart! How is your weekend going?#$b#";
    private const string NoMembershipYet = "We're currently in the process of setting up a brand-new membership system for our customers. Please check back soon to join!";
    private const string CenterComplete = "Unfortunately, due to unforeseen circumstances our Joja Membership offer is not currently available. I'm certain it will get sorted out soon!";
    private const string Membership = "Membership is now available! With a Joja Membership, you'll be able to make improvements in the community with the help of our dedicated personnel... for a fee, of course.#$b#" +
        "Oh, and another thing... Mayor Lewis promised us that if anyone else joined up, he'd let us turn that old community center into a Joja Warehouse. Isn't that wonderful?";
    private const string MembershipQuestion = "Membership costs 5000g. Well, would you like to join us?";
    private const string SignedUp = "Excellent! Welcome to Joja Corporation! Come back tomorrow and we can see about getting started on some community development projects... Oh, and don't forget your wallet! Hehe.#$b#" +
        "Now, let me call Mayor Lewis and see about gutting that nasty old community center...";
    private const string ComeBackLater = "Come back tomorrow and we can see about getting some community improvements started... Just make sure to bring a lot of money. Hehe.";
    private const string StillProcessing = "We're currently processing your last Community Development order. Please come back after the work is complete.";
    private const string FormQuestion = "I've got the Joja Community Development Form right here for you, {0}. Care to take a look?";
    private const string FormConfirm = "Excellent! We'll get our workers on it tonight. It should be ready for you by tomorrow.";
    private const string NoMoreProjects = "Ah! My favorite customer... Unfortunately I have no more community development projects available at the moment.";
    private const string TheaterOffer = "Ah, our favorite customer... I have exciting news for you! Joja headquarters has approved the construction of a new Joja 'entertainment opportunity' to replace the nearby Joja Warehouse. " +
        "We just need an investor willing to support our vision! So, naturally, I turn to you... our most devoted and generous Joja member.";
    private const string TheaterQuestion = "We could make this happen for a small investment of... *cough*... 500,000g...";
    private const string TheaterBought = "Half a mil...!$2#$b#*Ahem*... I mean... Excellent! Our Joja Construction Team will begin work on the new building tonight! Thank you for supporting our work.";

    // JojaCDMenu buttons 0-4: the rooms they replace, their prices and Strings/UI JojaCDMenu_Hover0-4.
    private static readonly string[] ProjectRooms = { "vault", "boiler", "crafts", "pantry", "fish" };
    private static readonly int[] ProjectPrices = { 40000, 15000, 25000, 35000, 20000 };
    private static readonly string[] ProjectTexts =
    {
        "Sửa chiếc xe buýt cũ và mở lại tuyến đi Sa mạc Calico.", "Sửa hệ thống xe goòng nối các nơi trong thung lũng.",
        "Sửa cây cầu dẫn sang mỏ đá.", "Dựng lại nhà kính trên nông trại của bạn.", "Dời tảng đá lấp lánh chắn suối trên núi để đãi quặng."
    };

    private static JojaMorrisDesk instance;
    private readonly MenuTicks clock = new();
    private readonly MenuComponent close = MenuComponent.CloseButton(0f, 0f, Width);
    private OnlineGameState online;
    private Texture2D form;
    private bool busy, boughtSomething;
    private float closeAt = -1f;
    private int openedFrame;

    internal static bool IsOpen => instance != null && instance.enabled;

    internal static bool TryInteract(Vector2? pointer, Vector3 standing, Vector2 facing)
    {
        if (TryColaMachine(pointer, standing, facing)) return true;
        if (LocationManager.Instance?.CurrentLocation?.LocationName != "JojaMart" ||
            !NpcShop.HitActionTile(pointer, standing, facing, DeskX, DeskY)) return false;
        var online = LocationManager.LocalFarmerComponent<OnlineGameState>();
        var snapshot = online == null ? null : online.Snapshot;
        var milestones = snapshot?.milestones;
        if (milestones == null)
        {
            NpcConversation.ShowNotice("Đang tải dữ liệu.");
            return true;
        }
        if (milestones.HasSeen("JojaMember")) TalkToMember(online, snapshot, milestones);
        else if (!milestones.HasSeen("JojaGreeting"))
        {
            Say(Greeting);
            online.JojaAction("greet", -1, null);
        }
        else
        {
            string welcome = snapshot.gameDay % 7 is 0 or 6 ? WeekendWelcome : FirstWelcome;
            bool shown = Array.Exists(snapshot.dailyEvents?.completed ?? Array.Empty<OnlineDailyEventStamp>(), stamp => stamp?.key == "community_center");
            if (!shown) Say(welcome + NoMembershipYet);
            else if (IsCenterComplete(milestones)) Say(welcome + CenterComplete);
            else Ask(welcome + Membership, MembershipQuestion, 0, () => NpcConversation.ShowChoices("Đăng ký làm thành viên Joja với giá 5.000g?",
                new (string, Action)[] { ("Có", () => Join(online)), ("Không", () => { }) }));
        }
        return true;
    }

    /// <summary>GameLocation.performAction "ColaMachine", in the Saloon's game room.</summary>
    private static bool TryColaMachine(Vector2? pointer, Vector3 standing, Vector2 facing)
    {
        if (LocationManager.Instance?.CurrentLocation?.LocationName != "Saloon" ||
            !NpcShop.HitActionTile(pointer, standing, facing, 37, 17) && !NpcShop.HitActionTile(pointer, standing, facing, 38, 17)) return false;
        var online = LocationManager.LocalFarmerComponent<OnlineGameState>();
        if (online == null || online.Snapshot == null) return false;
        NpcConversation.ShowChoices("Mua một lon Joja Cola với giá 75g?", new (string, Action)[]
        {
            ("Có", () =>
            {
                if (online.Snapshot.money < 75) NpcConversation.ShowNotice("Bạn không có đủ tiền.");
                else online.JojaAction("cola", -1, error => { if (error != null) NpcConversation.ShowNotice(error); });
            }),
            ("Không", () => { })
        });
        return true;
    }

    private static bool IsCenterComplete(OnlineMilestoneStatus milestones) =>
        milestones.rooms is { Length: > 0 } rooms && Array.TrueForAll(rooms, room => room.done);

    private static void TalkToMember(OnlineGameState online, OnlineGameSnapshot snapshot, OnlineMilestoneStatus milestones)
    {
        bool opened = milestones.HasSeen("joja_opening");
        if (!milestones.HasReceived("JojaMember")) Say(ComeBackLater);
        else if (opened && !milestones.HasSeen("ccMovieTheater"))
            Ask(TheaterOffer, TheaterQuestion, 1, () =>
            {
                if (snapshot.money < TheaterPrice) { NpcConversation.ShowNotice("Bạn không có đủ tiền."); return; }
                online.JojaAction("theater", -1, error => Answered(error, TheaterBought));
            });
        else if (Array.Exists(milestones.rooms ?? Array.Empty<OnlineBundleRoom>(),
            room => room is { done: true, rewardArrived: false } && milestones.HasSeen("joja_" + room.id))) Say(StillProcessing);
        else if (opened) Say(NoMoreProjects);
        else
            Ask(null, string.Format(FormQuestion, StartupSession.Farmer?.gender == 1 ? "miss" : "sir"), 0, () => Open(online));
    }

    private static List<NpcDialoguePage> Pages(string line) =>
        NpcDialogue.Parse(line, StartupSession.Farmer?.name ?? "farmer", StartupSession.Farmer == null || StartupSession.Farmer.gender != 1);

    private static void Say(string line) => NpcConversation.ShowPages("Morris", Pages(line));

    /// <summary>A line of Morris's that ends with "$q": his own box takes the answer.</summary>
    private static void Ask(string before, string question, int portrait, Action yes)
    {
        var pages = before == null ? new List<NpcDialoguePage>() : Pages(before);
        pages.Add(new NpcDialoguePage(question, portrait, false, new (string, Action)[] { ("Yes", yes), ("No", () => { }) }));
        NpcConversation.ShowPages("Morris", pages);
    }

    private static void Answered(string error, string line)
    {
        if (error == null) Say(line);
        else NpcConversation.ShowNotice(ApiErrorCodes.Is(error, ApiErrorCodes.NotEnoughMoney) ? "Bạn không có đủ tiền." : error);
    }

    /// <summary>JojaMart.answerDialogue "JojaSignUp_Yes".</summary>
    private static void Join(OnlineGameState online)
    {
        if (online.Snapshot.money < 5000) NpcConversation.ShowNotice("Bạn không có đủ tiền.");
        else online.JojaAction("join", -1, error => Answered(error, SignedUp));
    }

    /// <summary>JojaMart.viewJojaNote.</summary>
    private static void Open(OnlineGameState online)
    {
        if (instance == null)
        {
            var host = new GameObject("JojaCDMenu");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<JojaMorrisDesk>();
        }
        var catalog = Resources.Load<NpcCatalog>("NpcCatalog");
        instance.form = catalog != null ? catalog.jojaCDForm : null;
#if UNITY_EDITOR
        if (instance.form == null)
            instance.form = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Content/LooseSprites/JojaCDForm.png");
#endif
        instance.online = online;
        instance.busy = instance.boughtSomething = false;
        instance.closeAt = -1f;
        instance.openedFrame = Time.frameCount;
        instance.enabled = true;
        InputController.SuppressWorldUseAfterModal();
        // The villagers talk about it for a week.
        online.JojaAction("form", -1, null);
    }

    private void Close()
    {
        enabled = false;
        GameAudio.Play("bigDeSelect");
        InputController.SuppressWorldUseAfterModal();
        if (boughtSomething) Say(FormConfirm);
    }

    private void Update()
    {
        if (closeAt >= 0f && Time.unscaledTime >= closeAt) { Close(); return; }
        if (busy || Time.frameCount == openedFrame) return;
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true || GameKeys.Pressed(GameKey.Interact) || GameKeys.Pressed(GameKey.Menu) ||
            Gamepad.current?.buttonEast.wasPressedThisFrame == true)
            Close();
    }

    private bool Done(int project) => Array.Exists(online.Snapshot.milestones.rooms ?? Array.Empty<OnlineBundleRoom>(),
        room => room != null && room.done && room.id == ProjectRooms[project]);

    private static Rect Box(int project) => new(4f + project % 2 * 592f, 208f + project / 2 * 120f, 588f, 120f);

    private void OnGUI()
    {
        if (online == null || online.Snapshot?.milestones == null) { enabled = false; return; }
        Matrix4x4 previous = HudCanvas.Begin(-60);
        try
        {
            StardewUiAtlas.DrawFade(0.75f);
            Matrix4x4 screen = GUI.matrix;
            GUI.matrix = screen * Matrix4x4.Translate(new Vector2((int)(HudCanvas.Width / 2f) - 640, (int)(HudCanvas.Height / 2f) - 288));
            Vector2 mouse = Event.current.mousePosition;
            float ticks = clock.Next();
            if (Event.current.type != EventType.Repaint) { HandleMouse(mouse); return; }

            StardewUiAtlas.DrawSheet(form, new Rect(0f, 0f, Width, Height), new Rect(0, 0, 320, 144));
            close.Hover(mouse, ticks, 0.5f);
            close.Draw();
            string hover = null;
            for (int project = 0; project < 5; project++)
            {
                Rect box = Box(project);
                if (Done(project)) StardewUiAtlas.DrawSheet(form, new Rect(box.x + 16f, box.y + 16f, 64f, 64f), new Rect(0, 144, 16, 16));
                else if (box.Contains(mouse)) hover = string.Join("\n", GameText.Wrap(ProjectTexts[project], 384f, GameText.Face.Dialogue));
            }
            GUI.matrix = screen;
            StardewUiAtlas.DrawMoneyBox(new Vector2(HudCanvas.Width - 316f, 4f), online.Snapshot.money);
            GameText.DrawHoverText(hover, GameText.Face.Dialogue, HudCanvas.Width, HudCanvas.Height);
        }
        finally { HudCanvas.End(previous); }
    }

    /// <summary>JojaCDMenu.receiveLeftClick; a right click does nothing.</summary>
    private void HandleMouse(Vector2 mouse)
    {
        if (busy || closeAt >= 0f || Event.current.type != EventType.MouseDown) return;
        if (close.Clicked()) { Close(); return; }
        Event.current.Use();
        if (Event.current.button != 0) return;
        for (int project = 0; project < 5; project++)
            if (Box(project).Contains(mouse) && !Done(project)) { Buy(project); return; }
    }

    private void Buy(int project)
    {
        if (online.Snapshot.money < ProjectPrices[project]) { MoneyDial.Shake(); return; }
        busy = true;
        online.JojaAction("project", project, error =>
        {
            busy = false;
            if (error != null)
            {
                if (ApiErrorCodes.Is(error, ApiErrorCodes.NotEnoughMoney)) MoneyDial.Shake();
                else HudToast.ShowError(error);
                return;
            }
            GameAudio.Play("reward");
            boughtSomething = true;
            closeAt = Time.unscaledTime + 1f; // exitTimer = 1000
        });
    }
}
