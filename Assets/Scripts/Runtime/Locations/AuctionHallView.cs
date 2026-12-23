using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The land auction in its hall, built from the restored community center (LocationManager). "AuctionHall" is one shared map
/// for the whole server; "GrandAuction" is the same hall for one farmer alone, on the autumn event. The mayor runs the
/// session, NPC bidders sit in front, two guards keep the door and the villagers watch. The server plays the session
/// (AuctionHallEndpoints): this view polls it every second, voices what changed and draws the bidding board.
/// </summary>
internal sealed class AuctionHallView : MonoBehaviour
{
    internal const string HallLocation = "AuctionHall", GrandLocation = "GrandAuction";
    internal const string HallMap = "CommunityCenter_Refurbished";
    internal const string GuardSpeaker = "Vệ sĩ";

    // Tiles of the restored center's main hall: the entrance corridor runs x 32-33, y 18-23.
    private static readonly Vector2Int Arrival = new(32, 20);
    private static readonly Vector2Int LewisTile = new(32, 10);
    private static readonly Vector2Int[] GuardTiles = { new(31, 17), new(34, 17) };
    // The NPCs who bid, in front of everybody, facing the mayor.
    private static readonly Vector2Int[] BidderTiles = { new(29, 11), new(35, 11), new(27, 11), new(37, 11), new(31, 12) };
    // Rows facing the front, with the aisle at x 32-33 left free for farmers walking up.
    private static readonly Vector2Int[] CrowdTiles =
    {
        new(24, 13), new(25, 13), new(27, 13), new(28, 13), new(29, 13), new(30, 13),
        new(35, 13), new(36, 13), new(37, 13), new(38, 13), new(40, 13), new(41, 13),
        new(25, 15), new(26, 15), new(28, 15), new(29, 15), new(30, 15),
        new(35, 15), new(36, 15), new(37, 15), new(39, 15), new(40, 15),
        new(24, 11), new(26, 11), new(39, 11), new(41, 11)
    };
    private static readonly string[] CrowdNames =
    {
        "Pierre", "Caroline", "Abigail", "Robin", "Demetrius", "Maru", "Sebastian", "Gus", "Emily", "Haley",
        "Pam", "Penny", "Clint", "Marnie", "Jodi", "Kent", "Sam", "Vincent", "Jas", "Shane", "Leah",
        "Elliott", "Harvey", "Alex", "George", "Evelyn", "Willy", "Linus"
    };
    private static readonly string[] CrowdCheers = { "Ồ!", "Chà!", "Trời ơi!", "Hay quá!", "Ghê thật!", "Wow!" };
    private static readonly string[] CrowdChatter =
    {
        "Không biết hôm nay ai sẽ thắng nhỉ?",
        "Giá đất dạo này lên ghê quá!",
        "Mình chỉ đến xem cho vui thôi.",
        "Thửa đất này mà trồng dâu tây thì tuyệt.",
        "Thị trưởng hô giá nghe sướng tai thật.",
        "Mấy người ngồi hàng đầu toàn dân chơi đất cả đấy."
    };
    private static readonly string[] GuardLines =
    {
        "Hội trường đang tổ chức đấu giá đất. Xin giữ trật tự.",
        "Tôi được thị trưởng thuê đứng gác cửa. Chúc bạn may mắn!",
        "Muốn ra ngoài thì cứ đi thẳng cửa này nhé."
    };

    private const float PollSeconds = 1f, SpeechSeconds = 3.6f;

    private static AuctionHallView current;
    private static Rect panelRect;

    private readonly List<(string Name, Transform Transform)> actors = new();
    private Transform lewis;
    private int crowdStart;
    private readonly Queue<string> lewisQueue = new();
    private string lewisLine;
    private float lewisLineUntil;

    private StartupApiClient.AuctionHallStatus status;
    private float statusAt;
    private bool polling, bidding, participating;
    private float nextPoll;
    private int askedRound, greetedRound, hurryRound, announcedResultRound = -1;
    private bool grand, folded, showHistory;
    private StartupApiClient.AuctionHistory history;
    private readonly Dictionary<string, int> heardLines = new();
    private readonly Dictionary<string, Sprite> portraits = new();
    private NpcCatalog catalog;
    private string gavelText;
    private float gavelAt = -10f;
    private string message;
    private float messageUntil;
    private Texture2D font;

    internal static bool IsHall(string location) => location is HallLocation or GrandLocation;

    /// <summary>The TV channel: straight to the hall's entrance, facing the stage.</summary>
    internal static void Enter(bool grand = false)
    {
        var api = StartupSession.Api;
        if (api == null || !api.IsSignedIn)
        {
            NpcConversation.ShowNotice("Hãy đăng nhập để tham gia đấu giá đất.");
            return;
        }
        LocationManager.Instance?.WarpFarmer(grand ? GrandLocation : HallLocation, Arrival.x, Arrival.y, Vector2.up);
    }

    internal static void Attach(GameLocation map)
    {
        if (map == null || !IsHall(map.LocationName)) return;
        if (!map.TryGetComponent(out AuctionHallView view)) view = map.gameObject.AddComponent<AuctionHallView>();
        view.Arrive(map);
    }

    /// <summary>The board takes mouse clicks, so the farmer does not swing a tool through it.</summary>
    internal static bool IsPointerOverPanel(Vector2 mouseScreen) =>
        current != null && current.isActiveAndEnabled && current.status != null && !NpcConversation.IsOpen &&
        panelRect.Contains(new Vector2(mouseScreen.x, Screen.height - mouseScreen.y));

    private void OnEnable() => current = this;

    private void OnDisable()
    {
        if (current == this) current = null;
        // A request cut off by leaving the map never answers.
        polling = bidding = false;
    }

    private void Arrive(GameLocation map)
    {
        current = this;
        grand = map.LocationName == GrandLocation;
        status = null;
        showHistory = false;
        heardLines.Clear();
        gavelAt = -10f;
        participating = false;
        askedRound = greetedRound = hurryRound = 0;
        announcedResultRound = -1;
        lewisQueue.Clear();
        lewisLine = null;
        message = null;
        nextPoll = 0f;
        if (actors.Count == 0) SpawnCast(map);
    }

    private void SpawnCast(GameLocation map)
    {
        catalog = Resources.Load<NpcCatalog>("NpcCatalog");
        if (catalog == null) return;
        lewis = Spawn(map, "Lewis", Facing(catalog.characters.Find(npc => npc.name == "Lewis"), 2), LewisTile);
        Sprite guard = NpcSprites.CharacterIdle(catalog.bouncer?.animationFrames);
        foreach (var tile in GuardTiles) Spawn(map, GuardSpeaker, guard, tile);
        crowdStart = actors.Count;
        // A different handful of villagers turns up each day.
        var random = new System.Random(System.DateTime.Now.DayOfYear);
        var names = new List<string>(CrowdNames);
        for (int i = names.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (names[i], names[j]) = (names[j], names[i]);
        }
        int count = Mathf.Min(names.Count, 18);
        var tiles = new List<Vector2Int>(CrowdTiles);
        for (int i = 0; i < count && tiles.Count > 0; i++)
        {
            Vector2Int tile = tiles[random.Next(tiles.Count)];
            tiles.Remove(tile);
            // Mostly facing the mayor; a few turn to their neighbours.
            int facing = random.Next(6) switch { 0 => 1, 1 => 3, _ => 0 };
            Spawn(map, names[i], Facing(catalog.characters.Find(npc => npc.name == names[i]), facing), tile);
        }
    }

    private Transform Spawn(GameLocation map, string name, Sprite sprite, Vector2Int tile)
    {
        if (sprite == null) return null;
        Vector3 center = map.TileCenter(tile.x, tile.y);
        var actor = new GameObject("Auction " + name);
        actor.transform.SetParent(map.transform);
        actor.transform.position = center + NpcSprites.FeetOffset;
        var renderer = actor.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = WorldSortOrder.GetOrder(center.y);
        actors.Add((name, actor.transform));
        return actor.transform;
    }

    /// <summary>Seats the session's NPCs in front and says aloud what each of them just said.</summary>
    private void ShowBidders(StartupApiClient.AuctionNpc[] npcs, bool silent)
    {
        for (int i = 0; i < (npcs?.Length ?? 0); i++)
        {
            var npc = npcs[i];
            Transform actor = null;
            for (int j = crowdStart; j < actors.Count && actor == null; j++)
                if (actors[j].Name == npc.id) actor = actors[j].Transform;
            GameLocation map = GetComponent<GameLocation>();
            Vector2Int tile = BidderTiles[i % BidderTiles.Length];
            if (actor == null) actor = Spawn(map, npc.id, Facing(catalog?.characters.Find(villager => villager.name == npc.id), 0), tile);
            else if (!heardLines.ContainsKey(npc.id))
            {
                // A villager already in the crowd comes to the front row.
                Vector3 center = map.TileCenter(tile.x, tile.y);
                actor.position = center + NpcSprites.FeetOffset;
                actor.GetComponent<SpriteRenderer>().sortingOrder = WorldSortOrder.GetOrder(center.y);
            }
            bool isNew = !heardLines.TryGetValue(npc.id, out int heard) || heard != npc.lineTurn;
            heardLines[npc.id] = npc.lineTurn;
            if (!isNew || silent || actor == null) continue;
            FestivalActorFx.TextAboveHead(actor, npc.id, npc.line, npc.mood == "arrive" ? i * 700 : 0);
            if (npc.mood is "bid" or "win") FestivalActorFx.Jump(actor, npc.id);
            else if (npc.mood == "outbid") FestivalActorFx.Shake(actor, npc.id, 0.6f);
        }
    }

    private Sprite Portrait(string npc)
    {
        if (portraits.TryGetValue(npc, out Sprite sheet)) return sheet;
        return portraits[npc] = catalog?.characters.Find(villager => villager.name == npc)?.portrait;
    }

    private static string BidderName(string name, bool npc) => npc ? NpcNames.Of(name) + " (NPC)" : name;

    /// <summary>Idle frame for a facing (0 up, 1 right, 2 down, 3 left), as FestivalCast picks it.</summary>
    private static Sprite Facing(NpcDefinition definition, int facing)
    {
        Sprite[] frames = NpcSprites.CharacterFrames(definition?.animationFrames);
        int frame = facing switch { 0 => 8, 1 => 4, 3 => 12, _ => 0 };
        return frames.Length > frame ? frames[frame] : frames.Length > 0 ? frames[0] : null;
    }

    private static string Mayor => NpcNames.Of("Lewis");

    private void Update()
    {
        if (!polling && Time.unscaledTime >= nextPoll) Poll();
        if (Time.unscaledTime >= lewisLineUntil && lewisQueue.Count > 0) SayNow(lewisQueue.Dequeue());
        if (status?.phase == "gathering" && hurryRound != status.round && SecondsToOpen() <= 10f)
        {
            hurryRound = status.round;
            Say("Sắp bắt đầu rồi! Bà con vào chỗ đi nào!");
        }
    }

    private void Poll()
    {
        var api = StartupSession.Api;
        if (api == null || !api.IsSignedIn) { nextPoll = Time.unscaledTime + 3f; return; }
        polling = true;
        StartCoroutine(api.GetAuctionHall(grand, (value, error) =>
        {
            polling = false;
            nextPoll = Time.unscaledTime + PollSeconds;
            if (value != null) Apply(value);
            else if (!string.IsNullOrEmpty(error)) ShowMessage(error);
        }));
    }

    private void Apply(StartupApiClient.AuctionHallStatus next)
    {
        var previous = status;
        status = next;
        statusAt = Time.unscaledTime;
        bool sameRound = previous != null && previous.round == next.round;

        // The session that just ended: Lewis's third call.
        int resultRound = next.lastResult != null && next.lastResult.round > 0 ? next.lastResult.round : 0;
        if (announcedResultRound < 0) announcedResultRound = resultRound;
        else if (resultRound > announcedResultRound)
        {
            announcedResultRound = resultRound;
            ShowBidders(next.lastResult.npcs, false);
            AnnounceResult(next.lastResult);
        }
        if (next.phase is "gathering" or "bidding") ShowBidders(next.npcs, previous == null);

        if (next.phase == "idle") return;
        if (next.phase == "scheduled")
        {
            if (greetedRound != next.round && announcedResultRound != next.round - 1)
                Say($"Phiên tới đấu giá {next.parcelName}, bắt đầu sau {Clock(next.secondsToOpen)}. Bà con xem trước lô đất ở kênh Đất đai trên TV nhé!");
            greetedRound = next.round;
            return;
        }
        if (next.phase == "gathering" && greetedRound != next.round)
        {
            greetedRound = next.round;
            Say($"Chào bà con! Sắp đấu giá {next.parcelName}, chờ {Mathf.CeilToInt((float)next.secondsToOpen)} giây nữa nhé!");
        }
        if (next.phase != "bidding") return;

        if (askedRound != next.round)
        {
            askedRound = next.round;
            greetedRound = next.round;
            bool justOpened = previous != null && previous.round == next.round && previous.phase == "gathering";
            if (justOpened || previous == null || !sameRound)
            {
                GameAudio.Play("hammer");
                Say(next.highestBidder == null
                    ? $"Phiên đấu giá {next.parcelName} bắt đầu! Giá khởi điểm {next.minimumBid:N0}g!"
                    : $"Phiên đấu giá {next.parcelName} đang diễn ra! Giá hiện tại {next.highestBid:N0}g!");
            }
            if (next.canBid) AskToJoin(next);
        }

        if (!sameRound || previous.phase != "bidding") return;
        bool newBid = next.highestBidder != null &&
            (next.highestBid != previous.highestBid || next.highestBidder != previous.highestBidder);
        if (newBid)
        {
            // A new price interrupts whatever the mayor was saying.
            lewisQueue.Clear();
            SayNow($"{BidderName(next.highestBidder, next.highestIsNpc)} trả {next.highestBid:N0}g! Có ai trả cao hơn không?");
            GameAudio.Play("dwop");
            if (next.extensionsLeft < previous.extensionsLeft) ShowMessage($"Ra giá phút chót: đồng hồ trở lại {next.extendSeconds} giây.");
            CrowdReacts(3);
            if (previous.youAreWinning && !next.youAreWinning)
            {
                ShowMessage("Bạn đã bị trả giá cao hơn. Tiền đặt giá đã được hoàn lại.");
                ReloadFarmer();
            }
        }
        else if (next.calls > previous.calls)
        {
            GameAudio.Play("hammer");
            string count = next.calls == 1 ? "lần thứ nhất" : "lần thứ hai";
            Say(next.highestBidder == null
                ? $"Giá khởi điểm {next.minimumBid:N0}g... {count}! Có ai không?"
                : $"{next.highestBid:N0}g {count}!");
        }
    }

    private void AnnounceResult(StartupApiClient.AuctionHallResult result)
    {
        lewisQueue.Clear();
        if (result.sold)
        {
            GameAudio.Play("hammer");
            SayNow($"{result.price:N0}g lần thứ ba... CHỐT! {result.parcelName} thuộc về {BidderName(result.winner, result.npc)}!");
            gavelText = $"CHỐT! {result.price:N0}g";
            gavelAt = Time.unscaledTime;
            GameAudio.Play("reward");
            CrowdReacts(8);
            if (lewis != null) FestivalActorFx.Jump(lewis, "Lewis");
        }
        else SayNow("Không có ai trả giá... Thửa đất này sẽ được rao lại sau.");
        participating = false;
        if (!result.youWon) return;
        ReloadFarmer();
        NpcConversation.ShowPages("Lewis", new List<NpcDialoguePage>
        {
            new($"Xin chúc mừng! {result.parcelName} giờ là của cháu với giá {result.price:N0}g.", 1),
            new("Giấy tờ đất đã ghi vào sổ thị trấn, là của cháu vĩnh viễn. Về mở TV, vào kênh Đất đai là sang được khu đất mới!", 0)
        });
    }

    private void AskToJoin(StartupApiClient.AuctionHallStatus next)
    {
        GameAudio.Play("bigSelect");
        NpcConversation.ShowChoices(
            $"Phiên đấu giá {next.parcelName} đã bắt đầu! Bạn có muốn tham gia trả giá không?",
            new List<(string, System.Action)>
            {
                ("Có, tôi muốn đấu giá", () => participating = true),
                ("Không, tôi chỉ đứng xem", () => participating = false)
            });
    }

    private void CrowdReacts(int count)
    {
        for (int i = 0; i < count && actors.Count > crowdStart; i++)
        {
            var (name, actor) = actors[Random.Range(crowdStart, actors.Count)];
            if (actor == null) continue;
            FestivalActorFx.Jump(actor, name);
            if (i < 2) FestivalActorFx.TextAboveHead(actor, name, CrowdCheers[Random.Range(0, CrowdCheers.Length)]);
        }
    }

    private void Say(string line)
    {
        if (Time.unscaledTime >= lewisLineUntil && lewisQueue.Count == 0) SayNow(line);
        else if (lewisQueue.Count < 4) lewisQueue.Enqueue(line);
    }

    private void SayNow(string line)
    {
        lewisLine = line;
        lewisLineUntil = Time.unscaledTime + SpeechSeconds;
    }

    private void ShowMessage(string text)
    {
        message = text;
        messageUntil = Time.unscaledTime + 5f;
    }

    private float SecondsToOpen() =>
        status == null ? 0f : Mathf.Max(0f, (float)status.secondsToOpen - (Time.unscaledTime - statusAt));

    private float SecondsLeft() =>
        status == null ? 0f : Mathf.Max(0f, (float)status.secondsLeft - (Time.unscaledTime - statusAt));

    private static string Clock(double seconds)
    {
        int whole = Mathf.CeilToInt((float)seconds);
        return whole >= 3600 ? $"{whole / 3600}:{whole / 60 % 60:00}:{whole % 60:00}" : $"{whole / 60}:{whole % 60:00}";
    }

    private static void ReloadFarmer() =>
        LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>()?.Reload();

    private void Bid(long amount)
    {
        if (bidding || status == null || string.IsNullOrEmpty(status.parcelId)) return;
        if (amount < status.minimumBid) { ShowMessage($"Hãy trả ít nhất {status.minimumBid:N0}g."); return; }
        if (amount > status.yourMoney) { ShowMessage("Bạn không đủ tiền cho mức giá này."); return; }
        var api = StartupSession.Api;
        if (api == null) return;
        bidding = true;
        StartCoroutine(api.BidAuctionHall(status.parcelId, amount, grand, (value, error) =>
        {
            bidding = false;
            if (value != null)
            {
                GameAudio.Play("coin");
                ShowMessage("Đã trả giá! Tiền được giữ lại cho tới khi có người trả cao hơn.");
                Apply(value);
                ReloadFarmer();
            }
            else ShowMessage(error ?? "Không trả giá được.");
        }));
    }

    private void EnterAmount()
    {
        if (status == null) return;
        NpcConversation.ShowTextEntry($"Nhập giá (ít nhất {status.minimumBid:N0}g):", status.minimumBid.ToString(), text =>
        {
            string digits = new string(System.Array.FindAll((text ?? "").ToCharArray(), char.IsDigit));
            if (long.TryParse(digits, out long amount)) Bid(amount);
            else ShowMessage("Giá phải là một số.");
        });
    }

    /// <summary>Talking to the mayor, a guard or a villager in the hall.</summary>
    internal static bool TryTalk(Vector2? pointer, Vector2 standing, Vector2 facing)
    {
        if (current == null || !current.isActiveAndEnabled || NpcConversation.IsOpen) return false;
        string name = null;
        float best = 2.2f * 2.2f;
        foreach (var (actorName, actor) in current.actors)
        {
            if (actor == null) continue;
            Vector2 position = actor.position;
            Vector2 offset = position - standing;
            if (offset.sqrMagnitude >= best) continue;
            if (pointer.HasValue)
            {
                Vector2 delta = pointer.Value - position;
                if (Mathf.Abs(delta.x) > 0.65f || delta.y < -0.35f || delta.y > 1.8f) continue;
            }
            else if (Vector2.Dot(offset.normalized, facing) < 0.35f) continue;
            best = offset.sqrMagnitude;
            name = actorName;
        }
        if (name == null) return false;
        string line = name switch
        {
            "Lewis" => current.status?.phase switch
            {
                "scheduled" => $"Phiên tới còn {Clock(current.SecondsToOpen())} nữa mới bắt đầu. Cháu cứ về làm ruộng, sắp tới giờ sẽ có báo trước.",
                "gathering" => "Phiên sắp bắt đầu rồi, cháu đứng chờ một chút nhé.",
                "bidding" => "Muốn trả giá thì dùng bảng đấu giá phía trên. Ta sẽ hô to cho cả hội trường nghe!",
                _ => "Cảm ơn cháu đã đến hội trường đấu giá của thị trấn."
            },
            GuardSpeaker => GuardLines[Random.Range(0, GuardLines.Length)],
            _ when System.Array.Find(current.status?.npcs ?? System.Array.Empty<StartupApiClient.AuctionNpc>(), npc => npc.id == name) is { } bidder => bidder.line,
            _ => CrowdChatter[Random.Range(0, CrowdChatter.Length)]
        };
        NpcConversation.ShowPages(name, new List<NpcDialoguePage> { new(line, 0) });
        return true;
    }

    private void OnGUI()
    {
        if (status == null || NpcConversation.IsOpen || StardewUiAtlas.Cursors == null) return;
        if (font == null) font = StardewUiAtlas.FontBold;
        if (font == null) return;
        GUI.depth = -40;
        DrawLewisLine();
        DrawBoard();
        DrawGavel();
    }

    /// <summary>"CHỐT!" across the screen, struck big and settling, while the hall cheers.</summary>
    private void DrawGavel()
    {
        float age = Time.unscaledTime - gavelAt;
        if (age < 0f || age > 2.6f || string.IsNullOrEmpty(gavelText)) return;
        float scale = Mathf.Lerp(3.2f, 1.7f, Mathf.Clamp01(age / 0.18f));
        float shake = age < 0.35f ? Mathf.Sin(age * 90f) * 8f * (1f - age / 0.35f) : 0f;
        float width = GameText.Measure(gavelText, GameText.Face.Dialogue, scale) + 96f, height = 60f * scale;
        var box = new Rect((Screen.width - width) * 0.5f + shake, Screen.height * 0.5f - height * 0.5f, width, height);
        StardewUiAtlas.DrawStardewDialogueBox(box);
        GameText.Draw(new Rect(box.x + 20f, box.y + box.height * 0.28f, box.width - 40f, box.height * 0.6f), gavelText,
            GameText.Face.Dialogue, scale: scale, centered: true);
    }

    private void DrawLewisLine()
    {
        if (lewis == null || string.IsNullOrEmpty(lewisLine) || Time.unscaledTime >= lewisLineUntil) return;
        Camera camera = Camera.main;
        if (camera == null) return;
        Vector3 screen = camera.WorldToScreenPoint(lewis.position + Vector3.up * 2.3f);
        if (screen.z < 0f) return;
        const float scale = 0.8f;
        float width = Mathf.Min(GameText.Measure(lewisLine, GameText.Face.Dialogue, scale) + 48f, 760f);
        float height = GameText.MeasureHeight(lewisLine, width - 40f, GameText.Face.Dialogue, scale) + 30f;
        var box = new Rect(Mathf.Clamp(screen.x - width * 0.5f, 8f, Screen.width - width - 8f),
            Screen.height - screen.y - height, width, height);
        StardewUiAtlas.DrawStardewDialogueBox(box);
        GameText.Draw(new Rect(box.x + 20f, box.y + 14f, box.width - 40f, box.height - 20f), lewisLine,
            GameText.Face.Dialogue, scale: scale, centered: true);
    }

    private void DrawBoard()
    {
        bool live = status.phase is "gathering" or "bidding";
        bool showButtons = status.phase == "bidding" && status.canBid;
        bool details = !folded && !showHistory;
        float width = Mathf.Min(940f, Screen.width - 32f);
        float height = showHistory ? 400f : 128f + (details ? 58f + (live ? 118f : 0f) : 0f) + (showButtons ? 54f : 0f) + 34f;
        panelRect = new Rect((Screen.width - width) * 0.5f, 12f, width, height);
        StardewUiAtlas.DrawStardewDialogueBox(panelRect);
        float x = panelRect.x + 32f, w = panelRect.width - 64f, y = panelRect.y + 20f;

        string title = grand ? "PHIÊN ĐẤU GIÁ ĐẠI ĐIỀN" : status.round > 0 ? $"ĐẤU GIÁ ĐẤT · PHIÊN #{status.round}" : "ĐẤU GIÁ ĐẤT";
        Text(new Rect(x, y, w - 300f, 36f), title, 2f);
        Button(new Rect(x + w - 286f, y - 4f, 136f, 38f), showHistory ? "Bảng giá" : "Lịch sử", ToggleHistory);
        if (!showHistory) Button(new Rect(x + w - 142f, y - 4f, 142f, 38f), folded ? "Mở rộng" : "Thu gọn", () => folded = !folded);
        y += 42f;
        if (showHistory) { DrawHistory(x, y, w); return; }

        if (status.phase == "idle")
        {
            Text(new Rect(x, y, w, 32f), grand ? "Phiên của mùa này đã kết thúc." : "Hiện không còn thửa đất nào để đấu giá.", 1.7f);
            y += 62f;
        }
        else
        {
            string price = status.phase == "bidding"
                ? status.highestBidder == null ? $"Chưa ai trả giá · Khởi điểm {status.minimumBid:N0}g"
                    : $"{status.highestBid:N0}g · {BidderName(status.highestBidder, status.highestIsNpc)}{(status.youAreWinning ? " (bạn)" : "")}"
                : $"Khởi điểm {status.openingBid:N0}g";
            Text(new Rect(x, y, w, 34f), $"{status.parcelName}: {price}", 1.8f);
            y += 34f;
            float left = SecondsLeft();
            Text(new Rect(x, y, w, 30f), status.phase switch
            {
                "bidding" => $"Còn {Clock(left)}{(status.calls > 0 ? $" · hô lần {status.calls}!" : "")} · bước giá {status.step:N0}g · còn {status.extensionsLeft} lần gia hạn",
                "gathering" => $"Mở phiên sau {Clock(SecondsToOpen())} · {status.watchers} người chơi trong hội trường",
                _ => $"Phiên bắt đầu sau {Clock(SecondsToOpen())}"
            }, 1.6f);
            y += 32f;
        }

        if (details)
        {
            Text(new Rect(x, y, w, 54f), string.IsNullOrEmpty(status.info) ? "" : $"{status.place}, {status.soilTiles} ô trồng được. {status.info}", 1.35f);
            y += 58f;
            if (live)
            {
                float bidsWidth = Mathf.Min(300f, w * 0.34f);
                DrawBidders(x, y, w - bidsWidth - 12f);
                DrawBids(x + w - bidsWidth, y, bidsWidth);
                y += 118f;
            }
        }

        if (showButtons)
        {
            if (status.youAreWinning)
                Text(new Rect(x, y + 6f, w, 36f), "Bạn đang giữ giá cao nhất! Chờ thị trưởng gõ búa.", 1.7f);
            else if (!participating)
                Button(new Rect(x, y, 300f, 46f), "Tham gia trả giá", () => participating = true);
            else
            {
                long min = status.minimumBid, step = System.Math.Max(1, status.step);
                float bw = (w - 36f) / 4f;
                Button(new Rect(x, y, bw, 46f), $"Trả {min:N0}g", () => Bid(min), min <= status.yourMoney);
                Button(new Rect(x + (bw + 12f), y, bw, 46f), $"Trả {min + step * 2:N0}g", () => Bid(min + step * 2), min + step * 2 <= status.yourMoney);
                Button(new Rect(x + (bw + 12f) * 2f, y, bw, 46f), $"Trả {min + step * 5:N0}g", () => Bid(min + step * 5), min + step * 5 <= status.yourMoney);
                Button(new Rect(x + (bw + 12f) * 3f, y, bw, 46f), "Nhập giá...", EnterAmount);
            }
            y += 54f;
        }

        string footer = Time.unscaledTime < messageUntil && !string.IsNullOrEmpty(message) ? message
            : !string.IsNullOrEmpty(status.cannotBidReason) ? status.cannotBidReason
            : $"Tiền còn lại: {status.yourMoney:N0}g" + (bidding ? " · Đang gửi giá..." : "");
        Text(new Rect(x, y, w, 30f), footer, 1.45f);
    }

    /// <summary>The NPCs with their faces: whoever leads is lit, whoever gave up is dimmed.</summary>
    private void DrawBidders(float x, float y, float width)
    {
        var npcs = status.npcs ?? System.Array.Empty<StartupApiClient.AuctionNpc>();
        if (npcs.Length == 0)
        {
            Text(new Rect(x, y + 30f, width, 60f), "Phiên này đủ người chơi thật nên không có NPC.", 1.45f);
            return;
        }
        float cell = width / 5f;
        for (int i = 0; i < npcs.Length; i++)
        {
            var npc = npcs[i];
            var face = new Rect(x + cell * i + (cell - 64f) * 0.5f, y, 64f, 64f);
            Color before = GUI.color;
            if (npc.quit) GUI.color = new Color(1f, 1f, 1f, 0.45f);
            if (npc.leading) StardewUiAtlas.DrawTextureBox(new Rect(face.x - 6f, face.y - 6f, 76f, 76f), StardewUiAtlas.Cursors,
                new Rect(375, 357, 3, 3), Color.white, 4f, false);
            DrawFace(face, Portrait(npc.id), npc.mood switch { "bid" or "win" => 1, "outbid" => 5, "quit" or "lose" => 2, _ => 0 });
            NpcBitmapText.Draw(font, new Rect(x + cell * i, y + 66f, cell, 24f), NpcNames.Of(npc.id), 1.35f, true);
            NpcBitmapText.Draw(font, new Rect(x + cell * i, y + 88f, cell, 24f), npc.quit ? "Bỏ cuộc" : npc.personality, 1.1f, true);
            GUI.color = before;
        }
    }

    /// <summary>One expression of a portrait sheet (two 64 px columns); the plain one when the sheet does not have it.</summary>
    private static void DrawFace(Rect rect, Sprite sheet, int expression)
    {
        if (sheet == null) return;
        Rect area = sheet.textureRect;
        int columns = Mathf.Max(1, Mathf.RoundToInt(area.width / 64f)), rows = Mathf.Max(1, Mathf.RoundToInt(area.height / 64f));
        if (expression >= columns * rows) expression = 0;
        float cw = area.width / columns, ch = area.height / rows;
        var cut = new Rect((area.x + expression % columns * cw) / sheet.texture.width,
            (area.yMax - (expression / columns + 1) * ch) / sheet.texture.height, cw / sheet.texture.width, ch / sheet.texture.height);
        GUI.DrawTextureWithTexCoords(rect, sheet.texture, cut);
    }

    private void DrawBids(float x, float y, float width)
    {
        var bids = status.bids ?? System.Array.Empty<StartupApiClient.AuctionBid>();
        Text(new Rect(x, y, width, 24f), bids.Length == 0 ? "Chưa có lượt trả giá" : "Lượt trả giá mới nhất", 1.3f);
        for (int i = 0; i < Mathf.Min(4, bids.Length); i++)
            Text(new Rect(x, y + 24f + i * 22f, width, 22f), $"{bids[i].amount:N0}g · {(bids[i].you ? "Bạn" : BidderName(bids[i].bidder, bids[i].npc))}", 1.25f);
    }

    private void ToggleHistory()
    {
        showHistory = !showHistory;
        if (!showHistory) return;
        history = null;
        StartCoroutine(StartupSession.Api.GetAuctionHistory((value, error) => { if (value != null) history = value; else ShowMessage(error); }));
    }

    private void DrawHistory(float x, float y, float width)
    {
        var rows = history?.rows;
        if (rows == null || rows.Length == 0)
        {
            Text(new Rect(x, y, width, 32f), rows == null ? "Đang tải..." : "Chưa có phiên nào kết thúc.", 1.6f);
            return;
        }
        for (int i = 0; i < Mathf.Min(10, rows.Length); i++)
        {
            var row = rows[i];
            string when = System.DateTime.TryParse(row.endedUtc, null, System.Globalization.DateTimeStyles.AdjustToUniversal |
                System.Globalization.DateTimeStyles.AssumeUniversal, out var utc) ? utc.AddHours(7).ToString("dd/MM HH:mm") : "";
            Text(new Rect(x, y + i * 31f, width, 30f), $"{when} · {row.parcelName}: " + (row.sold
                ? $"{row.price:N0}g, {(row.you ? "bạn thắng" : BidderName(row.winner, row.npc))}" : "không ai mua") + (row.grand ? " (Đại Điền)" : ""), 1.4f);
        }
    }

    private void Text(Rect rect, string value, float scale) => NpcBitmapText.Draw(font, rect, value ?? "", scale);

    private void Button(Rect rect, string label, System.Action action, bool enabled = true)
    {
        Event e = Event.current;
        bool hovered = enabled && e != null && rect.Contains(e.mousePosition);
        StardewUiAtlas.DrawTextureBox(rect, StardewUiAtlas.Cursors, new Rect(375, 357, 3, 3),
            new Color(1f, 1f, 1f, hovered ? 1f : enabled ? 0.55f : 0.2f), 4f, false);
        Text(new Rect(rect.x + 10f, rect.y + 6f, rect.width - 20f, rect.height - 10f), label, 1.6f);
        // More than the farmer has: shown, faded, and not to be pressed.
        if (!hovered || e.type != EventType.MouseDown || e.button != 0) return;
        GameAudio.Play("smallSelect");
        e.Use();
        action();
    }

    private void OnDestroy()
    {
        foreach (var (_, actor) in actors)
            if (actor != null) Destroy(actor.gameObject);
        actors.Clear();
    }
}
