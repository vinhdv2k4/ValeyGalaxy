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
    private const float MenuWidth = 384f, CanvasWidth = 384f + 4f + 64f + 32f;
    private static readonly Rect OkSource = new(128, 256, 64, 64), NoSource = new(192, 256, 64, 64);
    private static readonly Rect EmptySource = new(32, 384, 16, 16), NettingSource = new(48, 384, 16, 16);
    private static readonly Rect PartitionArrow = new(412, 495, 5, 4);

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
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true || Keyboard.current?.eKey.wasPressedThisFrame == true ||
            Gamepad.current?.buttonEast.wasPressedThisFrame == true)
        {
            GameAudio.Play("smallSelect");
            if (confirmingEmpty) confirmingEmpty = false;
            else Close();
        }
    }

    private void OnGUI()
    {
        OnlineFishPond pond = FishPondView.PondState(pondId);
        if (pond == null) return;
        GUI.depth = -60;
        string status = StatusText(pond);
        bool needs = pond.hasUnresolvedNeeds && !string.IsNullOrEmpty(pond.neededItem) && !pond.hasCompletedRequest;
        float textHeight = Mathf.Max(GameText.LineHeight(GameText.Face.Small),
            GameText.MeasureHeight(status, MenuWidth - 64f, GameText.Face.Small));
        float boxHeight = 300f + textHeight + (needs ? 116f : 0f);
        float canvasHeight = 80f + boxHeight + 16f;
        float scale = Mathf.Min(1f, (Screen.width - 32f) / CanvasWidth, (Screen.height - 32f) / canvasHeight);
        Vector2 origin = new((Screen.width - CanvasWidth * scale) / 2f, (Screen.height - canvasHeight * scale) / 2f);
        Matrix4x4 previousMatrix = GUI.matrix;
        Color previousColor = GUI.color;
        if (Event.current.type == EventType.Repaint)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
        GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(scale, scale, 1f)) * previousMatrix;
        Vector2 mouse = Event.current.mousePosition;
        string hover = null;
        bool repaint = Event.current.type == EventType.Repaint;

        // PondQuery_Name in its own small box above the menu.
        string title = "Ao " + FishPondView.ItemName(pond.fish);
        float titleWidth = GameText.Measure(title, GameText.Face.Small) + 64f;
        if (repaint)
        {
            StardewUiAtlas.DrawTextureBox(new Rect((MenuWidth - titleWidth) / 2f, 0f, titleWidth, 64f),
                StardewUiAtlas.MenuTiles, StardewUiAtlas.MenuBoxSourceRect, Color.white, 1f);
            GameText.Draw(new Rect(0f, 18f, MenuWidth, 40f), title, GameText.Face.Small, Color.black, centered: true, shadow: false);
        }
        var box = new Rect(0f, 80f, MenuWidth, boxHeight);
        if (repaint)
        {
            StardewUiAtlas.DrawTextureBox(box, StardewUiAtlas.MenuTiles, StardewUiAtlas.MenuBoxSourceRect, Color.white, 1f);
            GameText.Draw(new Rect(0f, box.y + 32f, MenuWidth, 40f), $"Số lượng: {pond.population}/{pond.maxOccupants}",
                GameText.Face.Small, centered: true);
            DrawFish(pond, box.y + 84f);
            GameText.Draw(new Rect(32f, box.y + 236f, MenuWidth - 64f, textHeight + 8f), status, GameText.Face.Small, centered: true);
        }
        if (needs && repaint) DrawRequest(pond, box.y + 236f + textHeight + 24f);

        float right = MenuWidth + 4f, bottom = box.yMax;
        var emptyButton = new Rect(right, bottom - 256f, 64f, 64f);
        var nettingButton = new Rect(right, bottom - 192f, 64f, 64f);
        var okButton = new Rect(right, bottom - 64f, 64f, 64f);
        if (!confirmingEmpty)
        {
            if (emptyButton.Contains(mouse)) hover = "Tháo cạn ao";
            if (nettingButton.Contains(mouse)) hover = "Đổi kiểu lưới";
        }
        if (repaint)
        {
            StardewUiAtlas.DrawCursorsSprite(Grow(emptyButton, emptyButton.Contains(mouse)), EmptySource);
            StardewUiAtlas.DrawCursorsSprite(Grow(nettingButton, nettingButton.Contains(mouse)), NettingSource);
            StardewUiAtlas.DrawCursorsSprite(Grow(okButton, okButton.Contains(mouse)), OkSource);
        }

        bool click = Event.current.type == EventType.MouseDown && Event.current.button == 0 && !busy;
        if (confirmingEmpty)
        {
            var confirm = new Rect((MenuWidth - 400f) / 2f, box.y + boxHeight / 2f - 80f, 400f, 100f);
            var yes = new Rect(MenuWidth / 2f - 68f, confirm.yMax + 32f, 64f, 64f);
            var no = new Rect(MenuWidth / 2f + 4f, confirm.yMax + 32f, 64f, 64f);
            if (repaint)
            {
                GUI.color = new Color(0f, 0f, 0f, 0.75f);
                GUI.DrawTexture(new Rect(-origin.x / scale, -origin.y / scale, Screen.width / scale, Screen.height / scale),
                    Texture2D.whiteTexture);
                GUI.color = Color.white;
                StardewUiAtlas.DrawTextureBox(new Rect(confirm.x - 16f, confirm.y - 16f, confirm.width + 32f, confirm.height + 32f),
                    StardewUiAtlas.MenuTiles, StardewUiAtlas.MenuBoxSourceRect, Color.white, 1f);
                GameText.Draw(confirm, "Tháo cạn ao? Tất cả cá trong ao sẽ bị thả đi và không lấy lại được.",
                    GameText.Face.Small, centered: true);
                StardewUiAtlas.DrawCursorsSprite(Grow(yes, yes.Contains(mouse)), OkSource);
                StardewUiAtlas.DrawCursorsSprite(Grow(no, no.Contains(mouse)), NoSource);
            }
            if (click && yes.Contains(mouse))
            {
                Event.current.Use();
                Send("empty", () => { GameAudio.Play("fishSlap"); Close(); });
            }
            else if (click && no.Contains(mouse))
            {
                Event.current.Use();
                confirmingEmpty = false;
                GameAudio.Play("smallSelect");
            }
        }
        else if (click)
        {
            if (okButton.Contains(mouse))
            {
                Event.current.Use();
                GameAudio.Play("smallSelect");
                Close();
            }
            else if (nettingButton.Contains(mouse))
            {
                Event.current.Use();
                GameAudio.Play("drumkit6");
                Send("netting", null);
            }
            else if (emptyButton.Contains(mouse))
            {
                Event.current.Use();
                GameAudio.Play("smallSelect");
                confirmingEmpty = true;
            }
        }
        if (Event.current.type == EventType.MouseDown && Event.current.button == 1 && !busy)
        {
            Event.current.Use();
            GameAudio.Play("smallSelect");
            Close();
        }

        GUI.matrix = previousMatrix;
        if (repaint && !string.IsNullOrEmpty(hover)) GameText.DrawTooltip(hover, null, Screen.width, Screen.height);
        GUI.color = previousColor;
    }

    private static Rect Grow(Rect rect, bool hover) =>
        hover ? new Rect(rect.center - rect.size * 0.5125f, rect.size * 1.025f) : rect;

    /// <summary>The pond's capacity as fish in rows of five, bobbing; empty places are dark.</summary>
    private void DrawFish(OnlineFishPond pond, float top)
    {
        Sprite fish = FishPondView.ItemSprite(pond.fish, new Vector2(0.5f, 0.5f));
        if (fish == null) return;
        const float spacing = 13f * 4f;
        int columns = Mathf.Min(pond.maxOccupants, 5);
        for (int i = 0, column = 0, row = 0; i < pond.maxOccupants; i++)
        {
            float wave = Mathf.Sin(age + column * 0.75f + row * 0.25f) * 2f;
            var rect = new Rect(MenuWidth / 2f - spacing * columns * 0.5f + spacing * column, top + wave * 4f + row * 64f, 64f, 64f);
            DrawSprite(rect, fish, i < pond.population ? Color.white : new Color(0f, 0f, 0f, 0.4f));
            if (++column == 5) { column = 0; row++; }
        }
    }

    /// <summary>The request strip: "Mang đến:" with the item and how many.</summary>
    private static void DrawRequest(OnlineFishPond pond, float top)
    {
        Rect stripe = StardewUiAtlas.DividerStripeRect;
        StardewUiAtlas.DrawCursorsSprite(new Rect(16f, top - 24f, MenuWidth - 32f, 4f), stripe);
        StardewUiAtlas.DrawCursorsSprite(new Rect(44f, top + 28f, 20f, 16f), PartitionArrow);
        const string bring = "Mang đến:";
        GameText.Draw(new Rect(88f, top + 20f, 200f, 40f), bring, GameText.Face.Small);
        float x = 88f + GameText.Measure(bring, GameText.Face.Small) + 8f;
        Sprite item = FishPondView.ItemSprite(pond.neededItem, new Vector2(0.5f, 0.5f));
        if (item != null)
        {
            DrawSprite(new Rect(x, top + 4f, 64f, 64f), item, new Color(0f, 0f, 0f, 0.4f));
            DrawSprite(new Rect(x + 4f, top, 64f, 64f), item, Color.white);
        }
        if (pond.neededCount > 1)
        {
            string digits = pond.neededCount.ToString();
            for (int i = 0; i < digits.Length; i++)
                StardewUiAtlas.DrawCursorsSprite(new Rect(x + 48f + i * 15f, top + 48f, 15f, 21f),
                    StardewUiAtlas.TinyDigitSource(digits[i]));
        }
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
