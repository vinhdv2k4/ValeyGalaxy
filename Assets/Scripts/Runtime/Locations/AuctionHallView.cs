using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The live land auction in the auction hall: one shared map for the whole server, built from the
/// restored community center (LocationManager), reached from the TV's "Đấu giá đất" channel.
/// Mayor Lewis stands at the front and runs the session, two guards keep the door and the
/// villagers gather to watch. The server holds the session (TvEconomyEndpoints.AuctionHall): this
/// view polls it every second, has Lewis call out each new price and each of his three calls, asks
/// the farmer once a session opens whether they want to bid, and draws the bidding board.
/// </summary>
internal sealed class AuctionHallView : MonoBehaviour
{
    internal const string HallLocation = "AuctionHall";
    internal const string HallMap = "CommunityCenter_Refurbished";
    internal const string GuardSpeaker = "Vệ sĩ";

    // Tiles of the restored center's main hall: the entrance corridor runs x 32-33, y 18-23.
    private static readonly Vector2Int Arrival = new(32, 20);
    private static readonly Vector2Int LewisTile = new(32, 10);
    private static readonly Vector2Int[] GuardTiles = { new(31, 17), new(34, 17) };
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
        "Thị trưởng hô giá nghe sướng tai thật."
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
    private string message;
    private float messageUntil;
    private Texture2D font;

    /// <summary>The TV channel: straight to the hall's entrance, facing the stage.</summary>
    internal static void Enter()
    {
        var api = StartupSession.Api;
        if (api == null || !api.IsSignedIn)
        {
            NpcConversation.ShowNotice("Hãy đăng nhập để tham gia đấu giá đất.");
            return;
        }
        LocationManager.Instance?.WarpFarmer(HallLocation, Arrival.x, Arrival.y, Vector2.up);
    }

    internal static void Attach(GameLocation map)
    {
        if (map == null || map.LocationName != HallLocation) return;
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
        status = null;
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
        var catalog = Resources.Load<NpcCatalog>("NpcCatalog");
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
        StartCoroutine(api.GetAuctionHall((value, error) =>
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
            AnnounceResult(next.lastResult);
        }

        if (next.phase == "idle")
        {
            if (greetedRound != next.round) Say("Hôm nay đã hết đất để đấu giá rồi. Cảm ơn bà con đã đến!");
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
            SayNow($"{next.highestBidder} trả {next.highestBid:N0}g! Có ai trả cao hơn không?");
            GameAudio.Play("dwop");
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
            SayNow($"{result.price:N0}g lần thứ ba... CHỐT! {result.parcelName} thuộc về {result.winner}!");
            GameAudio.Play("reward");
            CrowdReacts(8);
            if (lewis != null) FestivalActorFx.Jump(lewis, "Lewis");
        }
        else SayNow("Không có ai trả giá... Thửa đất này sẽ được đấu giá lại ở phiên sau.");
        participating = false;
        if (!result.youWon) return;
        ReloadFarmer();
        NpcConversation.ShowPages("Lewis", new List<NpcDialoguePage>
        {
            new($"Xin chúc mừng! {result.parcelName} giờ là của cháu với giá {result.price:N0}g.", 1),
            new("Giấy tờ đất đã được ghi vào sổ của thị trấn. Cháu có thêm đất để canh tác rồi đấy!", 0)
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

    private float SecondsToNextCall() =>
        status == null ? 0f : Mathf.Max(0f, (float)status.secondsToNextCall - (Time.unscaledTime - statusAt));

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
        StartCoroutine(api.BidAuctionHall(status.parcelId, amount, (value, error) =>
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
                "gathering" => "Phiên sắp bắt đầu rồi, cháu đứng chờ một chút nhé.",
                "bidding" => "Muốn trả giá thì dùng bảng đấu giá phía trên. Ta sẽ hô to cho cả hội trường nghe!",
                _ => "Cảm ơn cháu đã đến hội trường đấu giá của thị trấn."
            },
            GuardSpeaker => GuardLines[Random.Range(0, GuardLines.Length)],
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
        float width = Mathf.Min(820f, Screen.width - 32f);
        bool showButtons = status.phase == "bidding" && status.canBid;
        float height = showButtons ? 268f : 206f;
        panelRect = new Rect((Screen.width - width) * 0.5f, 12f, width, height);
        StardewUiAtlas.DrawStardewDialogueBox(panelRect);
        float x = panelRect.x + 32f, w = panelRect.width - 64f, y = panelRect.y + 22f;

        Text(new Rect(x, y, w, 40f), $"ĐẤU GIÁ ĐẤT · PHIÊN #{status.round}", 2.2f);
        y += 42f;
        Text(new Rect(x, y, w, 32f), $"{status.parcelName} · {status.watchers} người trong hội trường", 1.6f);
        y += 34f;
        switch (status.phase)
        {
            case "gathering":
                Text(new Rect(x, y, w, 32f), $"Thị trưởng {Mayor} sẽ mở phiên sau {Mathf.CeilToInt(SecondsToOpen())} giây.", 1.7f);
                y += 34f;
                Text(new Rect(x, y, w, 32f), $"Giá khởi điểm {status.minimumBid:N0}g. Mỗi lần trả phải cao hơn ít nhất 100g.", 1.5f);
                break;
            case "bidding":
                Text(new Rect(x, y, w, 32f), status.highestBidder == null
                    ? $"Chưa ai trả giá · Khởi điểm {status.minimumBid:N0}g"
                    : $"Giá cao nhất: {status.highestBid:N0}g · {status.highestBidder}{(status.youAreWinning ? " (bạn)" : "")}", 1.8f);
                y += 34f;
                string calls = status.calls == 0 ? "Chưa hô" : $"Đã hô {status.calls}/3 lần";
                Text(new Rect(x, y, w, 32f), $"{calls} · lần hô tiếp theo sau {Mathf.CeilToInt(SecondsToNextCall())} giây", 1.6f);
                break;
            default:
                Text(new Rect(x, y, w, 32f), "Hiện không còn thửa đất nào để đấu giá.", 1.7f);
                break;
        }
        y += 38f;

        if (showButtons)
        {
            if (status.youAreWinning)
                Text(new Rect(x, y + 6f, w, 36f), "Bạn đang giữ giá cao nhất! Chờ thị trưởng hô đủ 3 lần.", 1.7f);
            else if (!participating)
                Button(new Rect(x, y, 300f, 46f), "Tham gia trả giá", () => participating = true);
            else
            {
                long min = status.minimumBid;
                float bw = (w - 36f) / 4f;
                Button(new Rect(x, y, bw, 46f), $"Trả {min:N0}g", () => Bid(min));
                Button(new Rect(x + (bw + 12f), y, bw, 46f), $"Trả {min + 400:N0}g", () => Bid(min + 400));
                Button(new Rect(x + (bw + 12f) * 2f, y, bw, 46f), $"Trả {min + 900:N0}g", () => Bid(min + 900));
                Button(new Rect(x + (bw + 12f) * 3f, y, bw, 46f), "Nhập giá...", EnterAmount);
            }
            y += 56f;
        }

        string footer = Time.unscaledTime < messageUntil && !string.IsNullOrEmpty(message)
            ? message
            : $"Số dư: {status.yourMoney:N0}g" + (bidding ? " · Đang gửi giá..." : "");
        Text(new Rect(x, y, w, 30f), footer, 1.45f);
    }

    private void Text(Rect rect, string value, float scale) => NpcBitmapText.Draw(font, rect, value ?? "", scale);

    private void Button(Rect rect, string label, System.Action action)
    {
        Event e = Event.current;
        bool hovered = e != null && rect.Contains(e.mousePosition);
        StardewUiAtlas.DrawTextureBox(rect, StardewUiAtlas.Cursors, new Rect(375, 357, 3, 3),
            hovered ? Color.white : new Color(1f, 1f, 1f, 0.55f), 4f, false);
        Text(new Rect(rect.x + 10f, rect.y + 6f, rect.width - 20f, rect.height - 10f), label, 1.6f);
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
