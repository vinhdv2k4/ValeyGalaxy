using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>FarmHouse TV interaction behavior.</summary>
public sealed class InteractableTV : MonoBehaviour
{
    private enum Channel { Weather, Fortune, Tips, Cooking, Fishing, Leaderboard, Land, LandAuction, Leave }
    private enum MenuPage { Channels, Leaderboard, Land }

    private static InteractableTV activeMenu;
    private Texture2D font;
    private ToolbarUI toolbar;
    private bool toolbarWasActive;
    private SpriteRenderer screen;
    private SpriteRenderer screenOverlay;
    private Sprite firstFrame;
    private Sprite secondFrame;
    private Sprite overlayFrame;
    private float screenAnimationStarted;
    private Channel playingChannel;
    private int broadcastStage;
    private MenuPage menuPage;
    private StartupApiClient.SeasonBoard board;
    private float boardAt;
    private int boardSeason, boardLeague;
    private string boardView;
    private Vector2 boardScroll;
    private StartupApiClient.TvLandStatus land;
    private Vector2 landScroll;
    private float landAt;
    // The lot whose fee is asked about: the second click pays it.
    private string confirmingLot;
    private string economyMessage;
    private bool economyBusy;

    public static bool IsMenuOpen => activeMenu != null;
    internal static void CloseMenu() => activeMenu?.CloseChannelMenu();

    private void Awake() => font = StardewUiAtlas.FontBold;

    public static bool TryInteract(Vector2? pointer, Vector3 standingPosition, Vector2 facing)
    {
        if (NpcConversation.IsOpen || IsMenuOpen ||
            LocationManager.Instance?.CurrentLocation?.LocationName != "FarmHouse") return false;

        InteractableTV nearest = null;
        float nearestDistance = float.MaxValue;
        foreach (InteractableTV tv in FindObjectsByType<InteractableTV>(FindObjectsSortMode.None))
        {
            if (!tv.isActiveAndEnabled) continue;
            SpriteRenderer renderer = tv.GetComponent<SpriteRenderer>();
            if (renderer == null || !renderer.enabled) continue;
            Bounds bounds = renderer.bounds;
            Vector2 target = bounds.ClosestPoint(standingPosition);
            float distance = Vector2.Distance(standingPosition, target);
            if (distance > 1.3f || distance >= nearestDistance) continue;
            if (pointer.HasValue)
            {
                if (!bounds.Contains(new Vector3(pointer.Value.x, pointer.Value.y, bounds.center.z)))
                    continue;
            }
            else if (Vector2.Dot(((Vector2)bounds.center - (Vector2)standingPosition).normalized,
                         facing.normalized) < 0.35f) continue;
            nearest = tv;
            nearestDistance = distance;
        }
        if (nearest == null) return false;
        nearest.OpenChannelMenu();
        return true;
    }

    private void OpenChannelMenu()
    {
        GameAudio.Play("select");
        if (font == null) font = StardewUiAtlas.FontBold;
        // These two channels are always available. The weekly shows follow the day of the week,
        // with Wednesday reruns appearing only after the first week.
        var options = new List<(string, Action)>();
        void Add(Channel channel, string label) => options.Add((label, () => SelectChannel(channel)));
        Add(Channel.Weather, "Dự báo thời tiết");
        Add(Channel.Fortune, "Bói toán");
        int day = Mathf.Max(1, FarmDayClock.Instance?.Day ?? 1);
        int weekday = (day - 1) % 7; // Monday = 0
        if (weekday == 0 || weekday == 3) Add(Channel.Tips, "Sống cùng đất mẹ");
        if (weekday == 6 || weekday == 2 && day > 7) Add(Channel.Cooking, "Nữ hoàng Nước sốt");
        // TV.checkForAction: channel 736, once Pam's letter told of it.
        if (FishingShow.Length > 0) Add(Channel.Fishing, "Bản tin câu cá");
        // These services must remain reachable regardless of the broadcast day.
        Add(Channel.Leaderboard, "Bảng xếp hạng nông trại");
        Add(Channel.Land, "Đất đai");
        Add(Channel.LandAuction, "Đấu giá đất");
        Add(Channel.Leave, "(Rời đi)");
        // TV.checkForAction: a question like any other.
        NpcConversation.ShowChoices("Chọn kênh:", options);
    }

    private void CloseChannelMenu()
    {
        GameAudio.Play("bigDeSelect");
        InputController.SuppressWorldUseAfterModal();
        bool wasEconomy = activeMenu == this && menuPage != MenuPage.Channels;
        if (activeMenu == this) activeMenu = null;
        if (toolbarWasActive && toolbar != null) toolbar.gameObject.SetActive(true);
        toolbar = null;
        toolbarWasActive = false;
        if (wasEconomy) TurnOffTV();
        menuPage = MenuPage.Channels;
    }

    private void Update()
    {
        if (screen != null && screen.enabled && secondFrame != null)
            screen.sprite = Mathf.FloorToInt((Time.unscaledTime - screenAnimationStarted) / 0.15f) % 2 == 0
                ? firstFrame : secondFrame;
        if (activeMenu != this || NpcConversation.IsOpen) return;
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;
        if (keyboard.escapeKey.wasPressedThisFrame) { CloseChannelMenu(); return; }
        if (menuPage != MenuPage.Leaderboard || board == null || economyBusy) return;
        if (keyboard.rightArrowKey.wasPressedThisFrame) ShowBoard((board.season + 1) % 4, board.league, board.view);
        if (keyboard.leftArrowKey.wasPressedThisFrame) ShowBoard((board.season + 3) % 4, board.league, board.view);
    }

    private void OnGUI()
    {
        if (font == null) font = StardewUiAtlas.FontBold;
        if (activeMenu != this || NpcConversation.IsOpen || StardewUiAtlas.Cursors == null || font == null) return;
        GUI.depth = -45;
        DrawEconomy();
    }

    private void SelectChannel(Channel choice)
    {
        // The land auction is held live in the auction hall: the channel takes the farmer there.
        if (choice == Channel.LandAuction) AuctionHallView.Enter();
        else if (choice == Channel.Leaderboard || choice == Channel.Land)
            OpenEconomy(choice);
        else if (choice != Channel.Leave) StartBroadcast(choice);
    }

    private void OpenEconomy(Channel channel)
    {
        menuPage = channel == Channel.Leaderboard ? MenuPage.Leaderboard : MenuPage.Land;
        // The farmer's own season and league first.
        boardSeason = -1;
        boardLeague = 0;
        boardView = "open";
        boardScroll = Vector2.zero;
        landScroll = Vector2.zero;
        confirmingLot = null;
        economyMessage = "Đang tải chương trình...";
        economyBusy = false;
        activeMenu = this;
        toolbar = FindAnyObjectByType<ToolbarUI>();
        toolbarWasActive = toolbar != null && toolbar.gameObject.activeSelf;
        if (toolbarWasActive) toolbar.gameObject.SetActive(false);
        SetScreen(channel, false);
        RefreshEconomy();
    }

    private void RefreshEconomy()
    {
        if (economyBusy) return;
        StartupApiClient api = StartupSession.Api;
        if (api == null || !api.IsSignedIn)
        {
            economyMessage = "Hãy đăng nhập để xem kênh này.";
            return;
        }
        economyBusy = true;
        economyMessage = "Đang tải...";
        if (menuPage == MenuPage.Leaderboard)
            StartCoroutine(api.GetSeasonBoard(boardSeason, boardLeague, boardView, (value, error) =>
            {
                if (value != null) { board = value; boardAt = Time.unscaledTime; }
                FinishEconomyRequest(error);
            }));
        else
            StartCoroutine(api.GetTvLand((value, error) =>
            {
                land = value; landAt = Time.unscaledTime; FinishEconomyRequest(error);
                if (error == null) FindAnyObjectByType<OnlineGameState>()?.Reload();
            }));
    }

    private void FinishEconomyRequest(string error)
    {
        economyBusy = false;
        economyMessage = error;
    }

    private void UnlockLand(StartupApiClient.TvLot lot)
    {
        if (economyBusy || land == null) return;
        if (land.rentDebt > 0) { economyMessage = "Thanh toán hóa đơn trong hộp thư trước."; return; }
        if (land.money < lot.price) { economyMessage = $"Bạn cần {lot.price:N0}g để mở khóa khu đất này."; return; }
        if (confirmingLot != lot.id)
        {
            confirmingLot = lot.id;
            economyMessage = $"Trả {lot.price:N0}g để sở hữu vĩnh viễn {lot.name}? Bấm lần nữa để đồng ý.";
            return;
        }
        confirmingLot = null;
        economyBusy = true;
        economyMessage = "Đang xử lý...";
        StartCoroutine(StartupSession.Api.UnlockTvLand(lot.id, lot.price, (value, error) =>
        {
            FinishEconomyRequest(error ?? $"{lot.name} đã là của bạn. Bấm \"Đến\" để sang khu đất.");
            if (error != null || value == null) return;
            land = value;
            landAt = Time.unscaledTime;
            landScroll = Vector2.zero;
            GameAudio.Play("purchase");
            FindAnyObjectByType<OnlineGameState>()?.Reload();
        }));
    }

    /// <summary>Loads the area's own map; the farmer arrives at its gate.</summary>
    private void GoToLand(StartupApiClient.TvLot lot)
    {
        if (economyBusy) return;
        // The map is built from the snapshot, which an area bought just now may not have reached yet.
        if (LandFields.Area(lot.location) is not { } area) { economyMessage = "Đang tải khu đất, hãy thử lại sau giây lát."; return; }
        CloseChannelMenu();
        Vector2Int arrival = LandAreaMap.Arrival(area);
        LocationManager.Instance?.WarpFarmer(lot.location, arrival.x, arrival.y, Vector2.up);
    }

    private void ViewLand(StartupApiClient.TvLot lot)
    {
        if (economyBusy) return;
        var area = new OnlineLandArea
        {
            lotId = lot.lotId, name = lot.name, map = lot.map, x = lot.x, y = lot.y, width = lot.width, height = lot.height, info = lot.info
        };
        CloseChannelMenu();
        Vector2 kept = landScroll;
        LandLotViewer.Begin(area, $"{LotStatus(lot)}. {LotSize(lot)}.", () =>
        {
            if (this == null) return;
            OpenEconomy(Channel.Land);
            landScroll = kept;
        });
    }

    private string AuctionTime()
    {
        int minutes = Mathf.CeilToInt(((float)land.secondsToAuction - (Time.unscaledTime - landAt)) / 60f);
        return minutes > 0 ? $" Đấu giá sau {(minutes >= 60 ? $"{minutes / 60} giờ {minutes % 60} phút" : $"{minutes} phút")}." : " Đang đấu giá!";
    }

    private static string LotSize(StartupApiClient.TvLot lot) => $"{lot.width}x{lot.height} ô, {lot.soilTiles} ô trồng được";

    private static string LotStatus(StartupApiClient.TvLot lot) => lot.status switch
    {
        "owned" => "Của bạn",
        "sale" => $"Phí mở khóa {lot.price:N0}g, trả một lần",
        "next" => $"Lên sàn phiên tới, khởi điểm {lot.price:N0}g",
        "auction" => $"Đấu giá, khởi điểm {lot.price:N0}g",
        _ => "Chủ đất: " + (lot.ownerIsNpc ? NpcNames.Of(lot.owner) + " (NPC), sẽ được rao lại" : lot.owner)
    };

    private void DrawEconomy()
    {
        float width = Mathf.Min(1000f, Screen.width - 48f);
        float height = Mathf.Min(620f, Screen.height - 40f);
        Rect box = new((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
        StardewUiAtlas.DrawStardewDialogueBox(box);
        string title = menuPage == MenuPage.Leaderboard ? "BẢNG XẾP HẠNG MÙA" : "ĐẤT ĐAI";
        DrawEconomyText(new Rect(box.x + 32f, box.y + 24f, box.width - 64f, 46f), title, 2.5f);
        float y = box.y + 84f;
        if (menuPage == MenuPage.Leaderboard) DrawBoard(box, y);
        else if (menuPage == MenuPage.Land && land != null)
        {
            DrawEconomyText(new Rect(box.x + 44f, y, box.width - 88f, 34f),
                $"Bạn có {land.areasHeld}/{land.maxAreas} khu đất. Số dư {land.money:N0}g." + AuctionTime(), 1.7f);
            y += 36f;
            DrawEconomyText(new Rect(box.x + 44f, y, box.width - 88f, 34f), land.rentDebt > 0
                ? $"Hóa đơn {land.rentDebt:N0}g của nông trại chính đang chờ ở hộp thư."
                : $"Nông trại chính: đã cuốc {land.farmTilesUsed}/{land.farmTileLimit} ô, thuê {land.baseFarmRentPrice:N0}g mỗi 7 ngày.", 1.5f);
            y += 38f;
            const float rowHeight = 112f;
            var lots = land.lots ?? Array.Empty<StartupApiClient.TvLot>();
            float listWidth = box.width - 88f, textWidth = listWidth - 190f;
            float listHeight = Mathf.Max(20f, box.yMax - y - 92f);
            landScroll = GUI.BeginScrollView(new Rect(box.x + 44f, y, listWidth, listHeight), landScroll,
                new Rect(0, 0, listWidth - 20f, Mathf.Max(listHeight - 1f, rowHeight * lots.Length)));
            try
            {
                for (int i = 0; i < lots.Length; i++)
                {
                    var lot = lots[i];
                    float rowY = i * rowHeight;
                    if (rowY + rowHeight < landScroll.y || rowY > landScroll.y + listHeight) continue;
                    DrawEconomyText(new Rect(0, rowY, textWidth, 30f), $"{lot.name} · {LotStatus(lot)}", 1.6f);
                    DrawEconomyText(new Rect(16f, rowY + 28f, textWidth - 16f, 26f), $"{lot.place}. {LotSize(lot)}.", 1.35f);
                    DrawEconomyText(new Rect(16f, rowY + 52f, textWidth - 16f, 52f), lot.info, 1.35f);
                    var button = new Rect(listWidth - 176f, rowY, 150f, 42f);
                    if (lot.status == "owned") { DrawEconomyAction(button, "Đến", () => GoToLand(lot)); continue; }
                    if (lot.status == "sale")
                    {
                        DrawEconomyAction(button, confirmingLot == lot.id ? "Đồng ý" : "Mở khóa", () => UnlockLand(lot));
                        button.y += 46f;
                    }
                    DrawEconomyAction(button, "Xem đất", () => ViewLand(lot));
                }
            }
            finally { GUI.EndScrollView(); }
        }
        if (!string.IsNullOrEmpty(economyMessage))
            DrawEconomyText(new Rect(box.x + 44f, box.yMax - 76f, box.width - 400f, 60f), economyMessage, 1.5f);
        DrawEconomyAction(new Rect(box.xMax - 348f, box.yMax - 76f, 140f, 48f), "Làm mới", RefreshEconomy);
        DrawEconomyAction(new Rect(box.xMax - 188f, box.yMax - 76f, 140f, 48f), "Đóng", CloseChannelMenu);
    }

    private static readonly string[] LeagueNames = { "Tân Binh", "Chủ Trại", "Đại Điền Chủ" };
    private static readonly string[] TierNames = { "chưa đạt mốc", "Đồng", "Bạc", "Vàng", "Kim Cương" };
    private static readonly string[] ShortSeasons = { "Xuân", "Hạ", "Thu", "Đông" };
    private static readonly (string View, string Label)[] BoardViews = { ("open", "Đang chờ chốt"), ("last", "Kỳ vừa chốt"), ("best", "Kỷ lục") };

    private void ShowBoard(int season, int league, string view)
    {
        if (economyBusy) return;
        (boardSeason, boardLeague, boardView) = (season, league, view);
        boardScroll = Vector2.zero;
        RefreshEconomy();
    }

    private void DrawBoard(Rect box, float y)
    {
        if (board?.mine == null) return;
        float left = box.x + 44f, wide = box.width - 88f;
        var mine = board.mine;
        DrawEconomyText(new Rect(left, y, wide, 30f),
            $"Mùa {ShortSeasons[mine.season]} năm {mine.year}, giải {LeagueNames[mine.league - 1]}: bạn đã bán {mine.revenue:N0}g nông sản tự làm.", 1.6f);
        string next = mine.nextAt > 0 ? $"Còn {mine.nextAt - mine.revenue:N0}g nữa là đạt mốc {TierNames[mine.tier + 1]}." : "Bạn đã đạt mốc cao nhất: Kim Cương!";
        if (mine.rentDiscount > 0) next += $" Lần thuê đất tới được giảm {mine.rentDiscount}%.";
        DrawEconomyText(new Rect(left, y + 30f, wide, 28f), next, 1.5f);
        y += 64f;

        float tab = wide / 6f;
        for (int i = 0; i < 4; i++)
        {
            int season = i;
            DrawEconomyAction(new Rect(left + i * tab, y, tab - 8f, 38f), Tab(ShortSeasons[i], board.season == i), () => ShowBoard(season, board.league, board.view));
        }
        DrawEconomyAction(new Rect(left + 4f * tab, y, 2f * tab, 38f), $"Giải {LeagueNames[board.league - 1]} >",
            () => ShowBoard(board.season, board.league % LeagueNames.Length + 1, board.view));
        y += 40f;
        for (int i = 0; i < BoardViews.Length; i++)
        {
            var (view, label) = BoardViews[i];
            DrawEconomyAction(new Rect(left + i * wide / 3f, y, wide / 3f - 8f, 38f), Tab(label, board.view == view), () => ShowBoard(board.season, board.league, view));
        }
        y += 44f;
        if (board.tiers is { Length: 4 })
            DrawEconomyText(new Rect(left, y, wide, 26f),
                $"Mốc: Đồng {board.tiers[0]:N0}g, Bạc {board.tiers[1]:N0}g, Vàng {board.tiers[2]:N0}g, Kim Cương {board.tiers[3]:N0}g", 1.3f);
        y += 28f;

        const float rowHeight = 32f;
        var entries = board.entries ?? Array.Empty<StartupApiClient.SeasonBoardRow>();
        float listHeight = Mathf.Max(20f, box.yMax - y - 92f);
        if (entries.Length == 0)
            DrawEconomyText(new Rect(left, y + 8f, wide, 60f), board.view == "open"
                ? "Chưa ai kết thúc mùa này trong kỳ đang mở." : "Chưa có kết quả nào.", 1.7f);
        else
        {
            boardScroll = GUI.BeginScrollView(new Rect(left, y, wide, listHeight), boardScroll,
                new Rect(0, 0, wide - 20f, Mathf.Max(listHeight - 1f, rowHeight * entries.Length)));
            try
            {
                for (int i = 0; i < entries.Length; i++)
                {
                    var entry = entries[i];
                    DrawEconomyText(new Rect(0, i * rowHeight, wide - 24f, 30f),
                        $"#{entry.rank} {entry.farmerName}{(entry.you ? " (bạn)" : "")}, năm {entry.year}: {entry.revenue:N0}g, {TierNames[Mathf.Clamp(entry.tier, 0, 4)]}", 1.5f);
                }
            }
            finally { GUI.EndScrollView(); }
        }
        if (string.IsNullOrEmpty(economyMessage))
        {
            int minutes = Mathf.Max(0, Mathf.CeilToInt(((float)board.secondsToSettle - (Time.unscaledTime - boardAt)) / 60f));
            DrawEconomyText(new Rect(left, box.yMax - 76f, box.width - 400f, 60f),
                $"Chốt hạng sau {minutes / 60} giờ {minutes % 60} phút (0, 8, 16 giờ). Kỳ này có {board.entrants} nông trại" +
                (board.view != "best" && board.entrants < board.fullBoard ? $"; dưới {board.fullBoard} thì chỉ thưởng hạng nhất." : "."), 1.3f);
        }
    }

    private static string Tab(string label, bool chosen) => chosen ? "[" + label + "]" : label;

    private void DrawEconomyText(Rect rect, string value, float scale) =>
        NpcBitmapText.Draw(font, rect, value ?? "", scale);

    private void DrawEconomyAction(Rect rect, string label, Action action)
    {
        Event current = Event.current;
        bool hovered = current != null && rect.Contains(current.mousePosition);
        if (hovered) StardewUiAtlas.DrawTextureBox(rect, StardewUiAtlas.Cursors,
            new Rect(375, 357, 3, 3), Color.white, 4f, false);
        DrawEconomyText(new Rect(rect.x + 12f, rect.y + 4f, rect.width - 24f, rect.height - 8f), label, 1.8f);
        if (hovered && current.type == EventType.MouseDown && current.button == 0)
        {
            GameAudio.Play("smallSelect");
            current.Use();
            action();
        }
    }

    private void StartBroadcast(Channel channel)
    {
        playingChannel = channel;
        broadcastStage = 1;
        if (channel == Channel.Cooking) QueenOfSauceShow.Tune();
        SetScreen(channel, false);
        NpcConversation.Closed -= OnDialogueClosed;
        NpcConversation.Closed += OnDialogueClosed;
        NpcConversation.ShowNotice(channel switch
        {
            Channel.Weather => "Chào mừng đến với chương trình Dự báo thời tiết!",
            Channel.Fortune => "Chào mừng đến với Lời sấm của Welwick...",
            Channel.Tips => "Sống cùng đất mẹ. Mẹo sống gần thiên nhiên cho nhà nông hiện đại!",
            Channel.Cooking => "Xin chào! Chính là ta, Nữ hoàng Nước sốt đây!",
            Channel.Fishing => "Chào mừng đến với kênh 736, bản tin câu cá theo mùa!",
            _ => string.Empty
        });
    }

    private void OnDialogueClosed()
    {
        if (broadcastStage == 1)
        {
            broadcastStage = 2;
            SetScreen(playingChannel, true);
            NpcConversation.ShowNotice(GetBroadcastContent());
        }
        else TurnOffTV();
    }

    private string GetBroadcastContent()
    {
        FarmDayClock clock = FarmDayClock.Instance;
        switch (playingChannel)
        {
            case Channel.Weather:
                return (clock?.WeatherForTomorrow ?? 0) switch
                {
                    1 => "Ngày mai trời sẽ mưa cả ngày.",
                    2 => "Ngày mai trời sẽ có gió cả ngày.",
                    3 => "Ngày mai sẽ có bão. Dự báo có sấm sét.",
                    4 => "Ngày mai trời quang đãng, thật đẹp cho lễ hội.",
                    5 => "Ngày mai dự báo có tuyết.",
                    _ => "Ngày mai sẽ là một ngày nắng đẹp."
                };
            case Channel.Fortune:
                float luck = clock?.DailyLuck ?? 0.001f;
                if (luck < -0.07f) return "Hôm nay các linh hồn rất không hài lòng.";
                if (luck < -0.02f) return "Hôm nay các linh hồn hơi bực bội.";
                if (luck > 0.07f) return "Hôm nay các linh hồn rất vui vẻ!";
                if (luck > 0.02f) return "Hôm nay các linh hồn đang vui.";
                return "Hôm nay các linh hồn không vui cũng không buồn. Ngày hôm nay nằm trong tay bạn.";
            case Channel.Tips:
                return "Kênh này hiện chưa phát sóng.";
            case Channel.Cooking:
                return QueenOfSauceShow.Episode();
            case Channel.Fishing:
                return FishingPages();
            default:
                return string.Empty;
        }
    }

    private static OnlineFishShowEntry[] FishingShow =>
        LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>()?.Snapshot?.quests?.fishingShow ?? Array.Empty<OnlineFishShowEntry>();

    /// <summary>
    /// TV.getFishingInfo: name, hours, weather and waters of the season's fish, four to a box. The channel's own strings
    /// (TV_Fishing_Channel_*) are not in this repository.
    /// </summary>
    private static string FishingPages()
    {
        var text = new System.Text.StringBuilder("---" + SeasonNames[(Mathf.Max(1, FarmDayClock.Instance?.Day ?? 1) - 1) / 28 % 4] + "---\n\n");
        var show = FishingShow;
        for (int i = 0; i < show.Length; i++)
        {
            if (i > 0) text.Append(i % 4 == 0 ? "#" : "\n");
            text.Append($"{QuestTextRenderer.ItemName(show[i].itemId)}...... {LocationWarp.FormatTime(show[i].from)}-{LocationWarp.FormatTime(show[i].to)}");
            if (show[i].weather != "both") text.Append(show[i].weather == "rainy" ? ", trời mưa" : ", trời nắng");
            foreach (string place in show[i].places) text.Append(place switch { "river" => ", sông", "ocean" => ", biển", _ => ", hồ" });
        }
        return text.ToString();
    }

    private static readonly string[] SeasonNames = { "Mùa xuân", "Mùa hè", "Mùa thu", "Mùa đông" };

    private void SetScreen(Channel channel, bool secondScene)
    {
        // The fishing channel is on LooseSprites/Cursors2 and keeps its one moving picture.
        bool fishing = channel == Channel.Fishing;
        Texture2D cursors = fishing ? FarmRanchAssets.Instance?.cursors2 : StardewUiAtlas.Cursors;
        if (cursors == null) return;
        if (screen == null)
        {
            var screenObject = new GameObject("TV Broadcast Screen");
            screenObject.transform.SetParent(transform, false);
            // Screen offset for the Budget TV (1466): (24, 0), drawn at scale 2.
            screenObject.transform.localPosition = new Vector3(0.375f, 2f, 0f);
            screen = screenObject.AddComponent<SpriteRenderer>();
            screen.sortingOrder = GetComponent<SpriteRenderer>().sortingOrder + 1;
        }
        ClearScreenFrames();
        Rect source = channel switch
        {
            Channel.Weather => secondScene ? new Rect(497, 305, 42, 28) : new Rect(413, 305, 42, 28),
            Channel.Fortune => secondScene ? new Rect(624, 305, 42, 28) : new Rect(540, 305, 42, 28),
            Channel.Tips => new Rect(517, 361, 42, 28),
            Channel.Cooking => new Rect(602, 361, 42, 28),
            Channel.Fishing => new Rect(172, 33, 42, 28),
            Channel.Leaderboard => new Rect(517, 361, 42, 28),
            Channel.Land => new Rect(602, 361, 42, 28),
            Channel.LandAuction => new Rect(602, 361, 42, 28),
            _ => Rect.zero
        };
        firstFrame = CreateCursorSprite(cursors, source, 32f);
        if (!secondScene || fishing)
            secondFrame = CreateCursorSprite(cursors,
                new Rect(source.x + source.width, source.y, source.width, source.height), 32f);
        screen.sprite = firstFrame;
        screenAnimationStarted = Time.unscaledTime;
        screen.enabled = true;
        SetScreenOverlay(channel, secondScene, cursors);
    }

    private void SetScreenOverlay(Channel channel, bool secondScene, Texture2D cursors)
    {
        if (screenOverlay == null)
        {
            var overlayObject = new GameObject("TV Broadcast Overlay");
            overlayObject.transform.SetParent(screen.transform, false);
            screenOverlay = overlayObject.AddComponent<SpriteRenderer>();
            screenOverlay.sortingOrder = screen.sortingOrder + 1;
        }
        screenOverlay.enabled = false;
        overlayFrame = null;
        if (!secondScene || channel != Channel.Weather && channel != Channel.Fortune) return;

        Rect source;
        if (channel == Channel.Weather)
        {
            int weather = FarmDayClock.Instance?.WeatherForTomorrow ?? 0;
            source = weather switch
            {
                1 => new Rect(465, 333, 13, 13),
                2 => new Rect(465, 359, 13, 13),
                3 => new Rect(413, 346, 13, 13),
                4 => new Rect(413, 372, 13, 13),
                5 => new Rect(465, 346, 13, 13),
                _ => new Rect(413, 333, 13, 13)
            };
            screenOverlay.transform.localPosition = new Vector3(0.09375f, -0.09375f, 0f);
        }
        else
        {
            float luck = FarmDayClock.Instance?.DailyLuck ?? 0.001f;
            source = luck < -0.07f ? new Rect(592, 346, 13, 13) :
                luck < -0.02f ? new Rect(540, 346, 13, 13) :
                luck > 0.07f ? new Rect(644, 333, 13, 13) :
                luck > 0.02f ? new Rect(592, 333, 13, 13) :
                new Rect(540, 333, 13, 13);
            screenOverlay.transform.localPosition = new Vector3(0.46875f, -0.03125f, 0f);
        }
        overlayFrame = CreateCursorSprite(cursors, source, 32f);
        screenOverlay.sprite = overlayFrame;
        screenOverlay.enabled = true;
    }

    private static Sprite CreateCursorSprite(Texture2D atlas, Rect source, float pixelsPerUnit)
        => AtlasSprites.FromTop(atlas, (int)source.x, (int)source.y, (int)source.width, (int)source.height,
            new Vector2(0f, 1f), pixelsPerUnit, false);

    private void ClearScreenFrames() => firstFrame = secondFrame = null;

    private void TurnOffTV()
    {
        broadcastStage = 0;
        NpcConversation.Closed -= OnDialogueClosed;
        if (screen != null) screen.enabled = false;
        if (screenOverlay != null) screenOverlay.enabled = false;
    }

    private void OnDisable()
    {
        CloseChannelMenu();
        TurnOffTV();
    }

    private void OnDestroy()
    {
        TurnOffTV();
        ClearScreenFrames();
        overlayFrame = null;
    }
}
