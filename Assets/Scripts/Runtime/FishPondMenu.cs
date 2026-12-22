using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// PondQueryMenu: the pond's name and population, its fish swaying in rows of five, how the fish are
/// doing or what they ask for, and the buttons to empty the pond (with a confirmation) or change the netting.
/// Strings\UI is not in this repository, so the lines are Vietnamese versions of PondQuery_*.
/// </summary>
internal sealed class FishPondMenu : MonoBehaviour
{
    private static readonly Rect OkSource = new(128, 256, 64, 64), NoSource = new(192, 256, 64, 64);
    private readonly MenuComponent empty = new(new Rect(388f, 0f, 64f, 64f), new Rect(32, 384, 16, 16));
    private readonly MenuComponent netting = new(new Rect(388f, 0f, 64f, 64f), new Rect(48, 384, 16, 16));
    private readonly MenuComponent ok = new(new Rect(388f, 0f, 64f, 64f), OkSource, 1f);
    private readonly MenuComponent yes = new(new Rect(124f, 0f, 64f, 64f), OkSource, 1f);
    private readonly MenuComponent no = new(new Rect(196f, 0f, 64f, 64f), NoSource, 1f);
    private readonly MenuTicks clock = new();

    private static readonly string[] StatusOk =
    {
        "Đàn cá có vẻ rất vui.", "Cá đang bơi lội tung tăng.", "Đàn cá trông khỏe mạnh.",
        "Lũ cá đang đùa nghịch dưới nước.", "Cá có vẻ thích ngôi nhà này.", "Mọi thứ trong ao đều ổn cả.",
        "Đàn cá đang thong thả kiếm ăn."
    };
    private static readonly string[] StatusPending =
    {
        "Đàn cá đang mong có {0} {1}.", "Lũ cá cứ ngóng lên mặt nước... Hình như chúng muốn {0} {1}.",
        "Nếu có {0} {1}, đàn cá sẽ sinh sôi thêm.", "Đàn cá cần {0} {1} để ao rộng chỗ hơn.",
        "Cá cứ bơi quanh chỗ cũ. Chúng muốn {0} {1}.", "Đàn cá đang thèm {0} {1}.",
        "Có vẻ đàn cá muốn bạn mang đến {0} {1}."
    };
    private static readonly string[] StatusComplete =
    {
        "Đàn cá rất vui vì nhận được {0}!", "Cá tung tăng mừng rỡ với {0}!", "{0} làm đàn cá phấn khởi hẳn lên!",
        "Đàn cá cảm ơn bạn vì {0}!", "Nhờ có {0}, ao cá đã rộng chỗ hơn!", "Cá nhảy lên mừng {0}!",
        "Đàn cá đã có {0}. Chúng sẽ sinh sôi thêm!"
    };

    /// <summary>
    /// PondQueryMenu.GetFishTalkSuffix: fish_talk_rude / _stiff / _demanding and fish_carnivorous speak in
    /// their own way (three lines each). Data/ObjectContextTags is not in this repository, so which fish has
    /// which manner is reconstructed here (RECONSTRUCTED, not checked against the 1.5 tags).
    /// </summary>
    private static string Manner(string fish) => FishPondView.IndexOf(fish) switch
    {
        128 or 158 or 837 or 165 or 700 => "Rude",
        698 or 708 or 267 or 800 => "Stiff",
        155 or 162 or 795 or 704 => "Demanding",
        144 or 699 or 707 or 136 or 130 or 148 or 149 or 151 or 705 or 836 => "Carnivore",
        _ => ""
    };

    // PondQuery_StatusRequestPending{suffix}{0-2}: {0} the count, {1} the item.
    private static readonly Dictionary<string, string[]> MannerPending = new()
    {
        ["Stiff"] = new[]
        {
            "Chúng tôi trân trọng đề nghị ngài mang đến {0} {1}. Xin cảm ơn.",
            "Theo quy định của ao, cần có {0} {1}. Mong ngài thu xếp.",
            "Đàn cá kính cẩn chờ {0} {1}."
        },
        ["Demanding"] = new[]
        {
            "Ta muốn {0} {1}. Ngay bây giờ!", "{0} {1}. Không bàn cãi gì thêm.",
            "Còn chần chừ gì nữa? Mang {0} {1} đến đây!"
        },
        ["Carnivore"] = new[]
        {
            "Đàn cá nhe hàm răng sắc lẹm... Chúng thèm {0} {1}.", "Lũ cá săn mồi đang đói. Chúng đòi {0} {1}.",
            "Có vẻ đàn cá sẽ dịu đi nếu có {0} {1}."
        },
    };
    // PondQuery_StatusRequestPending_Rude{0-2}_{Male|Female}.
    private static readonly string[] RudePendingMale =
    {
        "Ê, anh bạn kia! Đưa {0} {1} đây, đừng đứng đó nhìn!", "Này ông tướng, bọn tôi cần {0} {1}. Nhanh lên!",
        "Anh chậm chạp thật đấy. {0} {1}, nghe rõ chưa?"
    };
    private static readonly string[] RudePendingFemale =
    {
        "Ê, cô kia! Đưa {0} {1} đây, đừng đứng đó nhìn!", "Này cô nương, bọn tôi cần {0} {1}. Nhanh lên!",
        "Cô chậm chạp thật đấy. {0} {1}, nghe rõ chưa?"
    };
    // PondQuery_StatusRequestComplete{suffix}{0-2}: {0} the item.
    private static readonly Dictionary<string, string[]> MannerComplete = new()
    {
        ["Rude"] = new[] { "Hừ, {0} à. Cũng tạm được.", "Cuối cùng cũng có {0}. Lâu quá đấy!", "{0}? Ừ, coi như được." },
        ["Stiff"] = new[]
        {
            "Chúng tôi xin chân thành cảm ơn vì {0}.", "{0} đã được tiếp nhận. Trân trọng.",
            "Ao cá ghi nhận sự đóng góp {0} của ngài."
        },
        ["Demanding"] = new[] { "{0}. Đúng như ta yêu cầu.", "Được. {0} là thứ ta cần.", "{0}! Lần sau nhanh hơn nhé." },
        ["Carnivore"] = new[]
        {
            "Đàn cá xâu xé {0} trong chớp mắt!", "Lũ cá săn mồi hài lòng với {0}.", "{0} biến mất trong tích tắc. Đàn cá có vẻ no nê."
        },
    };

    private static FishPondMenu instance;
    private string pondId;
    private OnlineGameState online;
    private bool confirmingEmpty, busy;
    private float age;

    internal static bool IsOpen => instance != null && instance.enabled;

    internal static void Open(string pondId, OnlineGameState online)
    {
        if (instance == null)
        {
            var host = new GameObject("PondQueryMenu");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<FishPondMenu>();
        }
        instance.pondId = pondId;
        instance.online = online;
        instance.confirmingEmpty = instance.busy = false;
        instance.age = 0f;
        instance.enabled = true;
        InputController.SuppressWorldUseAfterModal();
    }

    internal static void Close()
    {
        if (!IsOpen) return;
        instance.enabled = false;
        InputController.SuppressWorldUseAfterModal();
    }

    private static int Day => FarmDayClock.Instance?.Day ?? 1;

    /// <summary>PondQueryMenu.getCompletedRequestString.</summary>
    internal static string CompletedText(OnlineFishPond pond, string neededItem)
    {
        var random = new System.Random(Day + (pond?.seedOffset ?? 0));
        string[] lines = MannerComplete.TryGetValue(Manner(pond?.fish), out string[] manner) ? manner : StatusComplete;
        return Capitalize(string.Format(lines[random.Next(lines.Length)], FishPondView.ItemName(neededItem)));
    }

    /// <summary>Lexicon.capitalize.</summary>
    private static string Capitalize(string text) =>
        string.IsNullOrEmpty(text) ? text : char.ToUpper(text[0]) + text.Substring(1);

    /// <summary>PondQueryMenu.UpdateState.</summary>
    private static string StatusText(OnlineFishPond pond)
    {
        var random = new System.Random(Day + pond.seedOffset);
        if (pond.population <= 0) return "Ao này không còn con cá nào.";
        if (!string.IsNullOrEmpty(pond.neededItem))
        {
            if (pond.hasCompletedRequest) return CompletedText(pond, pond.neededItem);
            if (pond.hasUnresolvedNeeds)
            {
                string count = pond.neededCount <= 1 ? "một" : pond.neededCount.ToString();
                string manner = Manner(pond.fish);
                string[] lines = manner == "Rude"
                    ? StartupSession.Farmer != null && StartupSession.Farmer.gender == 1 ? RudePendingFemale : RudePendingMale
                    : MannerPending.TryGetValue(manner, out string[] own) ? own : StatusPending;
                return Capitalize(string.Format(lines[random.Next(lines.Length)], count, FishPondView.ItemName(pond.neededItem)));
            }
        }
        if (FishPondView.IsCoralPond(pond))
            return $"{FishPondView.ItemName(pond.fish)} đang phát triển tốt.";
        return StatusOk[random.Next(StatusOk.Length)];
    }

    private void Update()
    {
        age += Time.unscaledDeltaTime;
        OnlineFishPond pond = FishPondView.PondState(pondId);
        if (pond == null || string.IsNullOrEmpty(pond.fish) && !busy) { if (!busy) Close(); return; }
        if (busy) return;
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true || GameKeys.Pressed(GameKey.Interact) ||
            Gamepad.current?.buttonEast.wasPressedThisFrame == true)
        {
            GameAudio.Play("smallSelect");
            Close();
        }
    }

    private void OnGUI()
    {
        OnlineFishPond pond = FishPondView.PondState(pondId);
        if (pond == null) return;
        Matrix4x4 previous = HudCanvas.Begin(-60);
        try
        {
            Matrix4x4 screen = GUI.matrix;
            StardewUiAtlas.DrawFade(0.75f);
            const GameText.Face face = GameText.Face.Small;
            bool needs = pond.hasUnresolvedNeeds && !string.IsNullOrEmpty(pond.neededItem) && !pond.hasCompletedRequest;
            var status = GameText.Wrap(StatusText(pond), 288f, face);
            float statusHeight = status.Count * GameText.LineHeight(face);
            // measureExtraTextHeight; the menu is centred by its whole height, the buttons by 512.
            int extra = Mathf.Max(0, (int)statusHeight - 90) + 4, total = 644 + extra;
            float buttons = total / 2 - 256;
            empty.Bounds.y = buttons + 216f;
            netting.Bounds.y = buttons + 280f;
            ok.Bounds.y = buttons + 408f;
            GUI.matrix = screen * Matrix4x4.Translate(new Vector2((int)HudCanvas.Width / 2 - 192, (int)HudCanvas.Height / 2 - total / 2));

            string title = "Ao " + FishPondView.ItemName(pond.fish); // PondQuery_Name
            float titleWidth = GameText.Measure(title, face);
            StardewUiAtlas.DrawBox(new Rect((int)(160f - titleWidth * 0.5f), 124f, (int)(titleWidth + 64f), 64f));
            GameText.DrawAt(new Vector2(192f - titleWidth * 0.5f, 156f - GameText.LineHeight(face) * 0.5f), title, face, Color.black);
            StardewUiAtlas.DrawGameMenuFrame(new Rect(0f, 192f, 384f, 320f + (needs ? 116f : 0f) + extra));
            string population = $"Số lượng: {pond.population}/{pond.maxOccupants}"; // PondQuery_Population
            GameText.DrawAt(new Vector2(192f - GameText.Measure(population, face) * 0.5f, 240f), population, face);
            bool repaint = Event.current.type == EventType.Repaint;
            if (repaint) DrawFish(pond);
            float statusWidth = 0f;
            foreach (string line in status) statusWidth = Mathf.Max(statusWidth, GameText.Measure(line, face));
            GameText.DrawAt(new Vector2(192f - statusWidth * 0.5f, 512f + extra - (needs ? 32f : 48f) - statusHeight), string.Join("\n", status), face);
            if (needs && repaint) DrawRequest(pond, 512f + extra);

            Vector2 mouse = Event.current.mousePosition;
            float ticks = clock.Next();
            string hover = null;
            ok.Hover(mouse, ticks);
            if (empty.Hover(mouse, ticks)) hover = "Tháo cạn ao";
            if (netting.Hover(mouse, ticks)) hover = "Đổi kiểu lưới";
            ok.Draw();
            empty.Draw();
            netting.Draw();
            if (confirmingEmpty) DrawConfirmation(screen, total / 2, mouse, ticks);
            else if (hover != null)
            {
                Vector2 corner = BagCursor.ScreenCorner();
                GameText.DrawHoverText(hover, face, corner.x, corner.y);
            }
            if (!busy) HandleClick();
        }
        finally { HudCanvas.End(previous); }
    }

    /// <summary>PondQuery_ConfirmEmpty in a 400 px box in the middle of the screen, with yes and no below it.</summary>
    private void DrawConfirmation(Matrix4x4 screen, float middle, Vector2 mouse, float ticks)
    {
        Matrix4x4 menu = GUI.matrix;
        GUI.matrix = screen;
        StardewUiAtlas.DrawFade(0.75f);
        GUI.matrix = menu;
        const string question = "Tháo cạn ao? Tất cả cá trong ao sẽ bị thả đi và không lấy lại được.";
        int height = (int)GameText.MeasureHeight(question, 400f, GameText.Face.Small);
        var box = new Rect(-8f, middle - height / 2, 400f, height);
        StardewUiAtlas.DrawBox(new Rect(box.x - 8f, box.y - 8f, box.width + 16f, box.height + 16f));
        GameText.Draw(box, question, GameText.Face.Small, shadow: false);
        yes.Bounds.y = no.Bounds.y = box.yMax + 32f;
        yes.Hover(mouse, ticks);
        no.Hover(mouse, ticks);
        yes.Draw();
        no.Draw();
    }

    private void HandleClick()
    {
        Event current = Event.current;
        if (current.type != EventType.MouseDown) return;
        if (current.button == 1)
        {
            current.Use();
            GameAudio.Play("smallSelect");
            Close();
        }
        else if (confirmingEmpty)
        {
            if (yes.Clicked()) Send("empty", () => { GameAudio.Play("fishSlap"); Close(); });
            else if (no.Clicked())
            {
                confirmingEmpty = false;
                GameAudio.Play("smallSelect");
            }
        }
        else if (ok.Clicked())
        {
            GameAudio.Play("smallSelect");
            Close();
        }
        else if (netting.Clicked())
        {
            GameAudio.Play("drumkit6");
            Send("netting", null);
        }
        else if (empty.Clicked())
        {
            GameAudio.Play("smallSelect");
            confirmingEmpty = true;
        }
    }

    /// <summary>The pond's capacity as fish in rows of five, bobbing; empty places are a faint black.</summary>
    private void DrawFish(OnlineFishPond pond)
    {
        Sprite fish = FishPondView.ItemSprite(pond.fish, new Vector2(0.5f, 0.5f));
        if (fish == null) return;
        int columns = Mathf.Min(pond.maxOccupants, 5);
        for (int i = 0, column = 0, row = 0; i < pond.maxOccupants; i++)
        {
            float wave = Mathf.Sin(age + column * 0.75f + row * 0.25f) * 2f;
            // drawInMenu at 0.75 of a 64 px slot.
            var rect = new Rect(192f - 26f * columns + 52f * column - 12f + 8f, (int)(wave * 4f) + row * 52f + 275.2f + 8f, 48f, 48f);
            DrawSprite(rect, fish, i < pond.population ? Color.white : new Color(0f, 0f, 0f, 0.35f));
            if (++column == 5) { column = 0; row++; }
        }
    }

    /// <summary>The request under a partition: a swaying arrow, "Bring", the item and how many.</summary>
    private static void DrawRequest(OnlineFishPond pond, float bottom)
    {
        StardewUiAtlas.DrawHorizontalPartition(bottom - 48f, 384f);
        float sway = 16f * Mathf.Sin(Time.unscaledTime * 1000f % 1570f / 500f);
        DrawArrow(new Vector2(56f + 8f * sway / 10f, bottom + 32f), new Color(0f, 0f, 0f, 0.35f));
        DrawArrow(new Vector2(60f + 8f * sway / 10f, bottom + 28f), Color.white);
        const string bring = "Mang đến:"; // PondQuery_StatusRequest_Bring
        GameText.DrawAt(new Vector2(88f, bottom + 24f), bring, GameText.Face.Small);
        float x = 88f + GameText.Measure(bring, GameText.Face.Small) + 4f;
        Sprite item = FishPondView.ItemSprite(pond.neededItem, new Vector2(0.5f, 0.5f));
        if (item != null)
        {
            DrawSprite(new Rect(x, bottom + 4f, 64f, 64f), item, new Color(0f, 0f, 0f, 0.4f));
            DrawSprite(new Rect(x + 4f, bottom, 64f, 64f), item, Color.white);
        }
        if (pond.neededCount <= 1) return;
        string digits = pond.neededCount.ToString();
        for (int i = 0; i < digits.Length; i++)
            StardewUiAtlas.DrawCursorsSprite(new Rect(x + 48f + i * 14f, bottom + 48f, 15f, 21f),
                StardewUiAtlas.TinyDigitSource(digits[i]), Color.white);
    }

    /// <summary>Cursors (412, 495, 5, 4) at 4x, a quarter turn clockwise about its corner.</summary>
    private static void DrawArrow(Vector2 at, Color color)
    {
        Matrix4x4 previous = GUI.matrix;
        GUI.matrix = previous * Matrix4x4.TRS(at, Quaternion.Euler(0f, 0f, 90f), Vector3.one);
        StardewUiAtlas.DrawCursorsSprite(new Rect(0f, 0f, 20f, 16f), new Rect(412, 495, 5, 4), color);
        GUI.matrix = previous;
    }

    private static void DrawSprite(Rect rect, Sprite sprite, Color color)
    {
        Texture2D texture = sprite.texture;
        Rect source = sprite.textureRect;
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTextureWithTexCoords(rect, texture, new Rect(source.x / texture.width, source.y / texture.height,
            source.width / texture.width, source.height / texture.height));
        GUI.color = previous;
    }

    private void Send(string action, Action done)
    {
        busy = true;
        online.FishPondAction(action, pondId, -1, null, error =>
        {
            busy = false;
            if (error != null) { NpcConversation.ShowNotice(error); return; }
            done?.Invoke();
        });
    }
}
