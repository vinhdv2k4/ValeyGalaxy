using System;
using System.Linq;
using DailyEvents;
using UnityEngine;

/// <summary>The Stardew Valley Fair: its booths (Event.checkAction at fall16, answerDialogue) and Lewis's judging.</summary>
internal sealed partial class DailyEventPlayer
{
    private GrangeJudgingWalk judging;

    /// <summary>The booths on Town-Fair's "Buildings" layer.</summary>
    private bool TryFairBooth(DailyEventDefinition entry, Vector2? pointer, Vector2 standing, Vector2 facing)
    {
        bool At(int left, int right, int y)
        {
            for (int x = left; x <= right; x++)
                if (NpcShop.HitActionTile(pointer, standing, facing, x, y)) return true;
            return false;
        }

        if (At(34, 35, 65)) // 87, 88: Event.cs.1659
            NpcConversation.ShowChoices("Mua Star Token? 50g mỗi token.", new (string, Action)[]
            {
                ("Mua", () => BuyStarTokens(entry)), ("Rời đi", () => { })
            });
        else if (At(33, 33, 70)) SpinWheel(entry); // 308, 309
        else if (At(23, 24, 62)) // 501, 502: Event.cs.1666
            NpcConversation.ShowChoices("Trò bắn ná: 50g mỗi lượt. Bắn trúng thật nhiều mục tiêu để nhận Star Token!",
                new (string, Action)[] { ("Chơi", () => PlaySlingshot(entry)), ("Rời đi", () => { }) });
        else if (At(23, 24, 70)) // 503, 504: Event.cs.1681
            NpcConversation.ShowChoices("Trò câu cá: 50g mỗi lượt. Câu được cá để nhận Star Token!",
                new (string, Action)[] { ("Chơi", () => PlayFairFishing(entry)), ("Rời đi", () => { }) });
        else if (At(30, 30, 56)) // 540: the hammer is only reached from the left side (Event.cs.1684)
        {
            if (NpcPathfinder.WorldToTile(standing).x != 29) NpcConversation.ShowNotice("Bạn phải đứng ở bên trái mới vung búa được.");
            else if (!FairStrengthGame.IsOpen)
                FairStrengthGame.Play(farmer, token => { if (token) Submit(entry, "strength", () => { }, x: 1); });
        }
        else if (At(16, 17, 52)) // 510, 511: Event.cs.1672
            NpcConversation.ShowChoices("Bạn muốn đổi Star Token lấy phần thưởng chứ?", new (string, Action)[]
            {
                ("Có", () => NpcShop.OpenFestival(entry.id, inventory)), ("Không", () => { })
            });
        else if (At(37, 39, 59)) OpenGrange(entry); // 349-351
        else if (At(46, 47, 87)) AskFortune(entry); // 505, 506
        else if (At(24, 33, 33)) FairFreeFood.Eat(farmer.GetComponent<NetworkCharacterStats>()); // 175, 176: a Survival Burger
        else return false;
        farmer.SetMovement(Vector2.zero);
        return true;
    }

    /// <summary>Event.buyStarTokens: a number picker, 50g per token.</summary>
    private void BuyStarTokens(DailyEventDefinition entry) =>
        MenuDialog.AskNumber("Bạn muốn mua bao nhiêu Star Token?", // Event.cs.1774
            count => Submit(entry, "tokens_buy", () => GameAudio.Play("purchase"), x: count),
            0, 999, 0, 50, () => session.Snapshot.money);

    /// <summary>Event "wheelBet": orange or green, wager tokens, and win or lose the wager.</summary>
    private void SpinWheel(DailyEventDefinition entry)
    {
        int tokens = Progress.starTokens;
        NpcConversation.ShowChoices("Đặt cược vào màu nào?", new (string, Action)[] // Event.cs.1652
        {
            ("Cam", () => Wager("orange")),
            ("Xanh lá", () => Wager("green")),
            ("Thôi", () => { })
        });

        void Wager(string colour)
        {
            if (tokens < 1) NpcConversation.ShowNotice("Bạn cần có Star Token để đặt cược.");
            else MenuDialog.AskNumber("Bạn muốn cược bao nhiêu Star Token?", bet => // Event.cs.1776
                Submit(entry, "wheel", () =>
                {
                    GameAudio.Play("smallSelect");
                    bool green = Progress.wheelLanded == 1;
                    FairWheelSpin.Play(green, colour == "green" == green, () => { });
                }, npc: colour, x: bet), 1, tokens, 1);
        }
    }

    /// <summary>The fortune teller: 100g for one reading a year (Event.cs.1691-1695, Event.readFortune).</summary>
    private void AskFortune(DailyEventDefinition entry)
    {
        if (Completed("fair/fortune/" + Date.Year) > 0)
        {
            ShowText("", "Ta đã xem vận mệnh cho con rồi... đi đi.");
            return;
        }
        if (session.Snapshot.money < 100)
        {
            ShowText("", "Con không đủ tiền trả công cho ta... Tiếc thật.");
            return;
        }
        NpcConversation.ShowChoices(FairFortune.Question, new (string, Action)[]
        {
            ("Xem vận mệnh (100g)", () => Submit(entry, "fortune", () => ShowText("", FairFortune.Compose(Online)))),
            ("Không", () => { })
        });
    }

    /// <summary>The farmer's bag as the online session keeps it (none in the editor's preview).</summary>
    private OnlineGameState Online => farmer.GetComponent<OnlineGameState>();

    private bool CanPayFor(int gold)
    {
        if (session.Snapshot.money >= gold) return true;
        NpcConversation.ShowNotice("Bạn không đủ tiền."); // Event.cs.1777 / 1780
        return false;
    }

    /// <summary>TargetGame for 50g, paid before it starts; the final score is sent for its star tokens.</summary>
    private void PlaySlingshot(DailyEventDefinition entry)
    {
        if (!CanPayFor(50)) return;
        Submit(entry, "slingshot_start", () => FairShootingGallery.Play(farmer,
            score => Submit(entry, "slingshot_game", () => { }, x: score, location: entry.map)));
    }

    /// <summary>FishingGame for 50g, paid before it starts.</summary>
    private void PlayFairFishing(DailyEventDefinition entry)
    {
        if (!CanPayFor(50)) return;
        Submit(entry, "fishing_start", () => FairFishingGame.Play(fishing, farmer,
            score => Submit(entry, "fishing_game", () => { }, x: score, location: entry.map)));
    }

    /// <summary>StorageContainer over the nine places of the farmer's stand (Event.onGrangeChange).</summary>
    private void OpenGrange(DailyEventDefinition entry)
    {
        if (Online == null) return;
        GrangeMenu.Open(Online, (action, slot, place, answered) =>
        {
            if (pending) { answered("Hãy đợi một chút."); return; }
            Submit(entry, action, () => answered(null), slot: slot, x: place, refused: answered);
        });
    }

    // ── Judging ───────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Event.initiateGrangeJudging: what lies on the stand now is scored; Lewis goes round the stands while everybody may
    /// walk on, and the three rivals have a word about it.
    /// </summary>
    private void StartGrangeJudging(DailyEventDefinition entry) => Submit(entry, "activity", () =>
    {
        SetLine(entry, "Marnie", "Hồi hộp quá... Mong là Lewis thích gian hàng của tôi!"); // Event.cs.1602
        SetLine(entry, "Pierre", "Suỵt... thị trưởng đang chấm điểm đấy."); // Event.cs.1604
        SetLine(entry, "Willy", "Mùi cá tươi thế kia thì ai mà cưỡng lại được."); // Event.cs.1606
        judging = GrangeJudgingWalk.Begin(Location, () => JudgingEnded(entry));
    });

    /// <summary>Event.interpretGrangeResults: the message, and what the rivals think of the result.</summary>
    private void JudgingEnded(DailyEventDefinition entry)
    {
        judging = null;
        if (festival != entry) return;
        int score = Progress.fairScore;
        SetLine(entry, "Pierre", score >= 90 ? "Hừm... Gian hàng của bạn thắng tôi rồi. Sang năm tôi sẽ lấy lại hạng nhất!" // 1591
            : "Ha ha! Lại một năm nữa gian hàng của tôi đứng đầu!"); // 1593
        SetLine(entry, "Marnie", score == -666 ? "Sao mặt Lewis đỏ bừng lên thế nhỉ?" // 1600
            : "Tôi không thắng, nhưng tham gia vẫn vui lắm!"); // 1595
        SetLine(entry, "Willy", "Thôi, mấy con cá này tối nay ta đem nấu súp vậy."); // 1597
        NpcConversation.ShowNotice("Thị trưởng Lewis đã chấm xong tất cả các gian hàng!"); // 1584
    }

    /// <summary>Event.checkAction on Lewis after the judging: the result and its star tokens.</summary>
    private void TakeGrangePrize(DailyEventDefinition entry) => Submit(entry, "grange_prize", () =>
    {
        int score = Progress.fairScore;
        GameAudio.Play(score == -666 ? "secret1" : score >= 75 ? "reward" : "newArtifact");
        ShowText("Lewis", score == -666
            ? "...Đ-đây là... quần đùi của ta?! Trời ơi... Này, cầm lấy 750 Star Token và đừng hé răng với ai chuyện này nhé!" // 1730
            : score >= 90 ? $"Gian hàng của bạn được {score} điểm... Hạng nhất! Xin chúc mừng! Đây là 1.000 Star Token." // 1723
            : score >= 75 ? $"Gian hàng của bạn được {score} điểm, hạng nhì! Làm tốt lắm. Đây là 500 Star Token." // 1726
            : score >= 60 ? $"Gian hàng của bạn được {score} điểm, hạng ba. Đây là 250 Star Token." // 1729
            : $"Gian hàng của bạn được {score} điểm, hạng tư. Đây là 50 Star Token. Sang năm cố gắng hơn nhé!"); // 1732
    });
}

/// <summary>
/// "advancedMove Lewis False 2 0 0 7 8 0 4 3000 3 0 4 3000 3 0 4 3000 3 0 4 3000 -14 0 2 1000" and Marnie's
/// "0 1 4 1000": the round goes on while the farmer plays elsewhere, and its end waits until they are back at the fair.
/// </summary>
internal sealed class GrangeJudgingWalk : MonoBehaviour
{
    private const float LongestSeconds = 60f;
    private GameLocation map;
    private string mapName;
    private bool walked;
    private float until;
    private Action finished;

    internal static GrangeJudgingWalk Begin(GameLocation map, Action finished)
    {
        var walk = new GameObject("Grange Judging").AddComponent<GrangeJudgingWalk>();
        DontDestroyOnLoad(walk.gameObject);
        walk.map = map;
        walk.mapName = map.LocationName;
        walk.finished = finished;
        walk.until = Time.time + LongestSeconds;
        Transform lewis = FestivalSceneRunner.CastMember(map, "Lewis"), marnie = FestivalSceneRunner.CastMember(map, "Marnie");
        if (marnie != null)
            FestivalWanderer.Follow(marnie, FestivalSceneRunner.Frames("Marnie"), new[] { new Vector2Int(0, 1), new Vector2Int(4, 1000) }, null);
        if (lewis == null) walk.walked = true;
        else
            FestivalWanderer.Follow(lewis, FestivalSceneRunner.Frames("Lewis"), new[]
            {
                new Vector2Int(2, 0), new Vector2Int(0, 7), new Vector2Int(8, 0), new Vector2Int(4, 3000), new Vector2Int(3, 0),
                new Vector2Int(4, 3000), new Vector2Int(3, 0), new Vector2Int(4, 3000), new Vector2Int(3, 0), new Vector2Int(4, 3000),
                new Vector2Int(-14, 0), new Vector2Int(2, 1000)
            }, () => walk.walked = true);
        return walk;
    }

    private void Update()
    {
        var player = DailyEventPlayer.Active;
        if (player == null || !player.AtFestival) { Destroy(gameObject); return; }
        if (!walked && Time.time < until && map != null) return;
        if (GameUi.IsModalOpen || FairMapGame.IsRunning || LocationManager.Instance?.IsWarping != false ||
            LocationManager.Instance.CurrentLocation?.LocationName != mapName) return;
        Destroy(gameObject);
        finished();
    }
}
