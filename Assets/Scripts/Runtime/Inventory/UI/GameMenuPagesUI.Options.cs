using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>OptionsPage and its elements, for the options that have a meaning in this game.</summary>
public sealed partial class GameMenuPagesUI
{
    private const int OptionRows = 7;
    private const float OptionX = 16f, OptionY = 36f, OptionStep = 78f, OptionLimit = Width - 64f;

    private readonly ListScroll optionScroll = new(Width, OptionRows, people: false);
    private List<Option> options;
    private Option heldOption;
    private int optionsOffset;

    private static readonly Color HalfInk = new(GameText.TextColor.r, GameText.TextColor.g, GameText.TextColor.b, 0.33f);
    private static readonly Color Wheat = new(245f / 255f, 222f / 255f, 179f / 255f);

    /// <summary>OptionsElement: places are measured from the row's own corner; a header has no control.</summary>
    private class Option
    {
        internal string Label;
        internal Rect Bounds = new(32f, 16f, 36f, 36f);
        internal float LabelDown;
        internal virtual bool Greyed => false;
        protected Color Ink => Greyed ? HalfInk : GameText.TextColor;
        protected Color Paper => new(1f, 1f, 1f, Greyed ? 0.33f : 1f);

        internal virtual void Press(Vector2 at) { }
        internal virtual void Hold(Vector2 at) { }
        internal virtual void Release(Vector2 at) { }

        internal virtual void Draw(Vector2 row) => SpriteText.Draw(Label, row.x + Bounds.x, row.y + Bounds.y + 12f);

        /// <summary>The label right of the control, in the small font on more lines when it is too long.</summary>
        protected void DrawLabel(Vector2 row)
        {
            float x = row.x + Bounds.xMax + 8f, y = row.y + Bounds.y + LabelDown;
            if (GameText.Measure(Label, GameText.Face.Dialogue) + x <= OptionLimit)
            {
                GameText.DrawAt(new Vector2(x, y), Label, GameText.Face.Dialogue, Ink);
                return;
            }
            var lines = GameText.Wrap(Label, OptionLimit - x, GameText.Face.Small);
            float line = GameText.LineHeight(GameText.Face.Small);
            y -= (int)((lines.Count - 1) * line / 2f);
            foreach (string text in lines)
            {
                GameText.DrawAt(new Vector2(x, y), text, GameText.Face.Small, Ink);
                y += line;
            }
        }
    }

    private sealed class CheckOption : Option
    {
        internal Func<bool> Get;
        internal Action<bool> Set;

        internal override void Press(Vector2 at)
        {
            GameAudio.Play("drumkit6");
            Set(!Get());
        }

        internal override void Draw(Vector2 row)
        {
            StardewUiAtlas.DrawCursorsSprite(new Rect(row + Bounds.position, Bounds.size), new Rect(Get() ? 236 : 227, 425, 9, 9));
            DrawLabel(row);
        }
    }

    private sealed class SliderOption : Option
    {
        internal Func<float> Get;
        internal Action<float> Set;

        internal SliderOption() => Bounds = new Rect(32f, 16f, 192f, 24f);

        internal override void Press(Vector2 at) => Hold(at);

        internal override void Hold(Vector2 at) =>
            Set(at.x < Bounds.x ? 0f : at.x > Bounds.xMax - 40f ? 1f : (int)((at.x - Bounds.x) / (Bounds.width - 40f) * 100f) / 100f);

        internal override void Draw(Vector2 row)
        {
            DrawLabel(row);
            Rect bar = new(row + Bounds.position, Bounds.size);
            StardewUiAtlas.DrawTextureBox(bar, StardewUiAtlas.Cursors, new Rect(403, 383, 6, 6), Color.white, 4f, false);
            StardewUiAtlas.DrawCursorsSprite(new Rect(bar.x + (bar.width - 40f) * Get(), bar.y, 40f, 24f), new Rect(420, 441, 10, 6));
        }
    }

    /// <summary>OptionsPlusMinus, and with a picture of its own to press OptionsPlusMinusButton.</summary>
    private sealed class StepOption : Option
    {
        private readonly string[] values;
        private readonly Rect? button;
        private readonly Rect buttonSource;
        private readonly Rect minus, plus;
        internal Func<int> Get;
        internal Action<int> Set;
        internal Action Do;
        internal Texture2D Sheet;

        internal StepOption(string[] values, Rect? buttonSource = null)
        {
            this.values = values;
            float wide = values.Max(value => (int)GameText.Measure(value, GameText.Face.Dialogue)) + 28f;
            Bounds = new Rect(32f, 16f, 56f + wide, 32f);
            float right = 0f;
            if (buttonSource is { } source)
            {
                this.buttonSource = source;
                button = new Rect(32f, 12f - (int)source.height / 2, source.width * 4f, source.height * 4f);
                right = source.width * 4f + 32f;
            }
            minus = new Rect(32f + right, 16f, 28f, 32f);
            plus = new Rect(Bounds.xMax - 32f + right, 16f, 28f, 32f);
            Bounds.width += right;
            float more = button == null ? 0f : button.Value.height - Bounds.height;
            if (more <= 0f) return;
            Bounds.y -= (int)more / 2;
            Bounds.height += more;
            LabelDown = (int)more / 2;
        }

        internal override void Press(Vector2 at)
        {
            if (button?.Contains(at) == true)
            {
                Do();
                return;
            }
            int step = minus.Contains(at) ? -1 : plus.Contains(at) ? 1 : 0, next = Get() + step;
            if (step == 0 || next < 0 || next >= values.Length) return;
            GameAudio.Play("drumkit6");
            Set(next);
        }

        internal override void Draw(Vector2 row)
        {
            int at = Get();
            if (button is { } place) StardewUiAtlas.DrawSheet(Sheet, new Rect(row + place.position, place.size), buttonSource);
            StardewUiAtlas.DrawCursorsSprite(new Rect(row + minus.position, minus.size), new Rect(177, 345, 7, 8), new Color(1f, 1f, 1f, at <= 0 ? 0.5f : 1f));
            GameText.DrawAt(row + new Vector2(minus.xMax + 4f, minus.y), values[Mathf.Clamp(at, 0, values.Length - 1)], GameText.Face.Dialogue, shadow: GameText.Shadow.None);
            StardewUiAtlas.DrawCursorsSprite(new Rect(row + plus.position, plus.size), new Rect(184, 345, 7, 8), new Color(1f, 1f, 1f, at >= values.Length - 1 ? 0.5f : 1f));
            DrawLabel(row);
        }
    }

    /// <summary>OptionsDropDown: open while the button is down, the row under the mouse chosen when it is let go.</summary>
    private sealed class DropOption : Option
    {
        private readonly Func<string[]> read;
        private string[] values;
        private int chosen;
        private float listY;
        private bool open;
        internal Func<int> Get;
        internal Action<int> Set;
        internal Func<bool> Off;
        internal Vector2 Row;

        internal DropOption(Func<string[]> read)
        {
            this.read = read;
            values = read();
            Bounds = new Rect(32f, 16f, (int)GameText.Measure("Windowed Borderless Mode   ", GameText.Face.Small) + 48f, 44f);
            foreach (string value in values)
                if (GameText.Measure(value, GameText.Face.Small) >= Bounds.width - 48f) Bounds.width = (int)(GameText.Measure(value, GameText.Face.Small) + 64f);
        }

        internal override bool Greyed => Off?.Invoke() == true;

        internal override void Press(Vector2 at)
        {
            if (Greyed) return;
            values = read();
            if (values.Length == 0) return;
            GameAudio.Play("shwip");
            open = true;
            listY = Bounds.y;
            Hold(at);
        }

        internal override void Hold(Vector2 at)
        {
            if (!open) return;
            // The list never goes under the screen's edge.
            listY = Mathf.Min(listY, BagCursor.ScreenCorner().y - Bounds.height * values.Length - Row.y);
            chosen = (int)Mathf.Clamp((at.y - listY) / Bounds.height, 0f, values.Length - 1);
        }

        internal override void Release(Vector2 at)
        {
            if (!open) return;
            GameAudio.Play("drumkit6");
            open = false;
            if (new Rect(Bounds.x, listY, Bounds.width - 48f, Bounds.height * values.Length).Contains(at)) Set(chosen);
        }

        internal override void Draw(Vector2 row)
        {
            Row = row;
            DrawLabel(row);
            if (!open)
            {
                var box = new Rect(row.x + Bounds.x, row.y + Bounds.y, Bounds.width - 48f, Bounds.height);
                StardewUiAtlas.DrawTextureBox(box, StardewUiAtlas.Cursors, new Rect(433, 451, 3, 3), Paper, 4f, false);
                string[] now = read();
                int at = Get();
                if (at >= 0 && at < now.Length)
                    GameText.DrawAt(new Vector2(box.x + 4f, box.y + 8f), now[at], GameText.Face.Small, Ink, GameText.Shadow.None);
            }
            StardewUiAtlas.DrawCursorsSprite(new Rect(row.x + Bounds.xMax - 48f, row.y + Bounds.y, 40f, 44f), new Rect(437, 450, 10, 11), open ? Wheat : Paper);
        }

        /// <summary>The open list, over the rows under it.</summary>
        internal void DrawList()
        {
            if (!open) return;
            var box = new Rect(Row.x + Bounds.x, Row.y + listY, Bounds.width - 48f, Bounds.height * values.Length);
            StardewUiAtlas.DrawTextureBox(box, StardewUiAtlas.Cursors, new Rect(433, 451, 3, 3), Color.white, 4f, false);
            for (int i = 0; i < values.Length; i++)
            {
                if (i == chosen && Event.current.type == EventType.Repaint)
                {
                    Color previous = GUI.color;
                    GUI.color = Wheat;
                    GUI.DrawTexture(new Rect(box.x, box.y + i * Bounds.height, box.width, Bounds.height), Texture2D.whiteTexture);
                    GUI.color = previous;
                }
                GameText.DrawAt(new Vector2(box.x + 4f, box.y + 8f + i * Bounds.height), values[i], GameText.Face.Small, shadow: GameText.Shadow.None);
            }
        }
    }

    private sealed class ButtonOption : Option
    {
        internal Action Do;

        internal ButtonOption(string label)
        {
            Label = label;
            Bounds = new Rect(32f, 0f, (int)GameText.Measure(label, GameText.Face.Dialogue) + 64f, 68f);
        }

        internal override void Press(Vector2 at) => Do();

        internal override void Draw(Vector2 row)
        {
            Rect box = new(row + Bounds.position, Bounds.size);
            StardewUiAtlas.DrawTextureBox(box, StardewUiAtlas.Cursors, new Rect(432, 439, 9, 9), Color.white, 4f);
            float half = (int)(GameText.Measure(Label, GameText.Face.Dialogue) / 8f) * 4, down = (int)(GameText.LineHeight(GameText.Face.Dialogue) / 8f) * 4;
            GameText.DrawAt(new Vector2(box.center.x - half, box.center.y - down), Label, GameText.Face.Dialogue, shadow: GameText.Shadow.None);
        }
    }

    /// <summary>OptionsInputListener: the action with its key, and the button to give it another; without an action all go back to the first ones.</summary>
    private sealed class KeyOption : Option
    {
        internal GameKey? Action;
        /// <summary>What is written on the darkened screen while a key is waited for, or null.</summary>
        internal string Asking;

        internal KeyOption() => Bounds = new Rect(Width - 32f - 112f, 11f, 84f, 44f);

        internal override void Press(Vector2 at)
        {
            if (Action == null)
            {
                GameKeys.Reset();
                return;
            }
            GameAudio.Play("breathin");
            GameKeys.KeepListening();
            Asking = "Nhấn phím mới...";
        }

        internal override void Draw(Vector2 row)
        {
            GameText.DrawAt(new Vector2(row.x + 32f, row.y + 16f), Action is { } action ? Label + ": " + GameKeys.NameOf(action) : Label, GameText.Face.Dialogue);
            Rect button = new(row + Bounds.position, Bounds.size);
            var source = new Rect(294, 428, 21, 11);
            StardewUiAtlas.DrawCursorsSprite(new Rect(button.x - 4f, button.y + 4f, button.width, button.height), source, new Color(0f, 0f, 0f, 0.35f));
            StardewUiAtlas.DrawCursorsSprite(button, source);
        }
    }

    private KeyOption askingKey;

    /// <summary>OptionsInputListener.receiveKeyPress: true while a new key is waited for.</summary>
    private bool ListenForKey()
    {
        if (askingKey == null) return false;
        GameKeys.KeepListening();
        if (Keyboard.current is not { } keyboard || !keyboard.anyKey.wasPressedThisFrame) return true;
        foreach (var control in keyboard.allKeys)
        {
            if (control == null || !control.wasPressedThisFrame) continue;
            if (control.keyCode == Key.Escape) GameAudio.Play("bigDeSelect");
            else if (GameKeys.IsInUse(control.keyCode, askingKey.Action.Value))
            {
                askingKey.Asking = "Phím này đã được dùng. Hãy nhấn phím khác...";
                return true;
            }
            else
            {
                GameKeys.Set(askingKey.Action.Value, control.keyCode);
                GameAudio.Play("coin");
            }
            askingKey.Asking = null;
            askingKey = null;
            return true;
        }
        return true;
    }

    private void DrawAskingKey()
    {
        if (askingKey == null) return;
        Vector2 corner = GUI.matrix.inverse.MultiplyPoint3x4(Vector3.zero), end = BagCursor.ScreenCorner();
        Color before = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.75f);
        if (Event.current.type == EventType.Repaint) GUI.DrawTexture(new Rect(corner, end - corner), Texture2D.whiteTexture);
        GUI.color = before;
        // Utility.getTopLeftPositionForCenteringOnScreen(192, 64), whatever the text's own length.
        GameText.DrawAt((corner + end) / 2f - new Vector2(96f, 32f), askingKey.Asking, GameText.Face.Dialogue, Color.white, GameText.Shadow.None);
    }

    private static Option KeyRow(string label, GameKey action) => new KeyOption { Label = label, Action = action };

    private static Option Check(string label, string flag) => new CheckOption
        { Label = label, Get = () => GameOptions.Is(flag), Set = on => GameOptions.Set(flag, on) };

    /// <summary>A switch that already had its own key before this page.</summary>
    private static Option Pref(string label, string key, bool fallback) => new CheckOption
    {
        Label = label, Get = () => PlayerPrefs.GetInt(key, fallback ? 1 : 0) != 0, Set = on =>
        {
            PlayerPrefs.SetInt(key, on ? 1 : 0);
            PlayerPrefs.Save();
        }
    };

    private static Option Volume(string label, GameAudio.Channel channel) => new SliderOption
        { Label = label, Get = () => GameAudio.GetChannelVolume(channel), Set = value => GameAudio.SetChannelVolume(channel, value) };

    private static string[] Percents(int from, int to, int step = 5) =>
        Enumerable.Range(0, (to - from) / step + 1).Select(i => from + i * step + "%").ToArray();

    // ── The screen ───────────────────────────────────────────────────────────────────────────

    private static readonly (FullScreenMode Mode, string Name)[] WindowModes =
    {
        (FullScreenMode.Windowed, "Cửa sổ"), (FullScreenMode.ExclusiveFullScreen, "Toàn màn hình"), (FullScreenMode.FullScreenWindow, "Cửa sổ không viền")
    };

    /// <summary>setDropDownToProperValue: the mode the game is in and the window, or both others from the window.</summary>
    private static (FullScreenMode Mode, string Name)[] ShownModes()
    {
        FullScreenMode now = Screen.fullScreenMode;
        return WindowModes.Where(mode => mode.Mode == FullScreenMode.Windowed || mode.Mode == now ||
            now is not (FullScreenMode.ExclusiveFullScreen or FullScreenMode.FullScreenWindow)).ToArray();
    }

    private static List<(int Width, int Height)> resolutions;

    private static List<(int Width, int Height)> Resolutions => resolutions ??= Screen.resolutions
        .Where(mode => mode.width >= 1280).Select(mode => (mode.width, mode.height)).Distinct().ToList();

    internal static void SetWindow(FullScreenMode mode)
    {
        // Out of the window at the monitor's own size, back into one a little smaller.
        Resolution monitor = Screen.currentResolution;
        if (mode == FullScreenMode.Windowed) Screen.SetResolution(Mathf.Min(1280, monitor.width), Mathf.Min(720, monitor.height), mode);
        else Screen.SetResolution(monitor.width, monitor.height, mode);
    }

    private List<Option> BuildOptions()
    {
        int photo = 0;
        var list = new List<Option>
        {
            new() { Label = "Chung:" },
            Check("Luôn chạy", GameOptions.AutoRun),
            Pref("Hiện chân dung", "GameMenu.ShowPortraits", true),
            Pref("Hiện chân dung người bán", "GameMenu.ShowMerchantPortraits", true),
            Check("Luôn hiện ô dụng cụ sẽ tác động", GameOptions.ToolHitAlways),
            Check("Ẩn ô dụng cụ sẽ tác động khi di chuyển", GameOptions.ToolHitStill),
            new DropOption(() => new[] { "Giữ rồi thả", "Kéo ngược lại" })
            {
                Label = "Cách bắn ná", Get = () => GameOptions.Is(GameOptions.LegacySlingshot) ? 1 : 0,
                Set = value => GameOptions.Set(GameOptions.LegacySlingshot, value == 1)
            },
            Pref("Hiện thông tin chế tạo nâng cao", "GameMenu.AdvancedCrafting", false),

            new() { Label = "Âm thanh:" },
            Volume("Âm lượng nhạc", GameAudio.Channel.Music),
            Volume("Âm lượng hiệu ứng", GameAudio.Channel.Sound),
            Volume("Âm lượng môi trường", GameAudio.Channel.Ambient),
            Volume("Âm lượng bước chân", GameAudio.Channel.Footsteps),
            new DropOption(() => new[] { "Mặc định", "1", "2", "3", "4" })
            {
                Label = "Tiếng báo cá cắn câu", Get = () => GameOptions.BiteChime + 1, Set = value =>
                {
                    GameOptions.BiteChime = value - 1;
                    GameOptions.PlayBiteChime();
                }
            },
            Check("Tiếng gõ chữ khi hội thoại", GameOptions.DialogueTyping),
            Check("Tắt tiếng động vật", GameOptions.MuteAnimals),

            new() { Label = "Đồ họa:" },
            new DropOption(() => ShownModes().Select(mode => mode.Name).ToArray())
            {
                Label = "Chế độ cửa sổ", Get = () => Array.FindIndex(ShownModes(), mode => mode.Mode == Screen.fullScreenMode),
                Set = value => SetWindow(ShownModes()[value].Mode)
            },
            new DropOption(() => Resolutions.Select(size => size.Width + " x " + size.Height).ToArray())
            {
                Label = "Độ phân giải", Off = () => Screen.fullScreenMode != FullScreenMode.ExclusiveFullScreen,
                Get = () => Resolutions.FindIndex(size => size.Width == Screen.width && size.Height == Screen.height),
                Set = value => Screen.SetResolution(Resolutions[value].Width, Resolutions[value].Height, FullScreenMode.ExclusiveFullScreen)
            },
            new CheckOption
            {
                Label = "Đồng bộ dọc (VSync)", Get = () => QualitySettings.vSyncCount > 0, Set = on =>
                {
                    QualitySettings.vSyncCount = on ? 1 : 0;
                    PlayerPrefs.SetInt("GameMenu.VSync", on ? 1 : 0);
                    PlayerPrefs.Save();
                }
            },
            new StepOption(Percents(75, 150))
            {
                Label = "Tỉ lệ giao diện", Get = () => Mathf.RoundToInt((GameOptions.UiScale - 0.75f) * 20f), Set = value => GameOptions.UiScale = 0.75f + value * 0.05f
            },
            Check("Hiện nền phía sau trình đơn", GameOptions.MenuBackgrounds),
            Pref("Ghim thanh công cụ", ToolbarUI.PinPref, false),
            new StepOption(Percents(75, 200))
            {
                Label = "Mức thu phóng", Get = () => Mathf.RoundToInt((CameraFollow.ZoomLevel - 0.75f) * 20f), Set = value => CameraFollow.ZoomLevel = 0.75f + value * 0.05f
            },
            Pref("Hiện nút thu phóng", QuestLogButton.ZoomButtonsPref, false),
            new SliderOption { Label = "Độ rõ của tuyết", Get = () => GameOptions.SnowTransparency, Set = value => GameOptions.SnowTransparency = value },
            Check("Hiện chớp sáng màn hình", GameOptions.ScreenFlash),

            new() { Label = "Điều khiển:" },
            Pref("Đảo chiều cuộn thanh công cụ", ToolbarUI.InvertScrollPref, false),
            new KeyOption { Label = "Đặt lại các phím" },
            KeyRow("Kiểm tra / Tương tác", GameKey.Interact),
            KeyRow("Dùng dụng cụ", GameKey.UseTool),
            KeyRow("Mở trình đơn", GameKey.Menu),
            KeyRow("Mở nhật ký", GameKey.Journal),
            KeyRow("Mở bản đồ", GameKey.Map),
            KeyRow("Đi lên", GameKey.Up),
            KeyRow("Đi sang trái", GameKey.Left),
            KeyRow("Đi xuống", GameKey.Down),
            KeyRow("Đi sang phải", GameKey.Right),
            KeyRow("Chạy / Đi bộ", GameKey.Run),
            KeyRow("Đổi hàng thanh công cụ", GameKey.ToolbarSwap),
            KeyRow("Trình đơn biểu cảm", GameKey.Emote),

            new() { Label = "Chụp ảnh bản đồ:" },
            new StepOption(Percents(25, 100, 25), new Rect(72, 31, 18, 16))
            {
                Label = "Mức thu phóng", Sheet = secondaryCursors, Get = () => photo, Set = value => photo = value, Do = () =>
                {
                    MapScreenshot.Take(this, (photo + 1) * 0.25f);
                    GameAudio.Play("cameraNoise");
                }
            }
        };
        list.InsertRange(list.FindIndex(option => option.Label == "Chụp ảnh bản đồ:"),
            Enumerable.Range(0, 12).Select(slot => KeyRow("Ô túi đồ " + (slot + 1), GameKey.Slot1 + slot)));
        if (System.IO.Directory.Exists(MapScreenshot.Folder)) list.Add(new ButtonOption("Mở thư mục ảnh") { Do = MapScreenshot.OpenFolder });
        return list;
    }

    private void LeaveOptions()
    {
        if (options != null) PlayerPrefs.Save();
        optionScroll.Release();
        heldOption = askingKey = null;
        // OptionsPage is made anew with each menu.
        options = null;
    }

    private static Vector2 OptionCorner(int row) => new(OptionX, OptionY + row * OptionStep);

    private void DrawOptions()
    {
        options ??= BuildOptions();
        if (Event.current.type != EventType.Repaint && askingKey == null) HandleOptions();
        for (int row = 0; row < OptionRows && optionsOffset + row < options.Count; row++) options[optionsOffset + row].Draw(OptionCorner(row));
        optionScroll.Draw(optionsOffset, options.Count, mouse, ticks);
        (heldOption as DropOption)?.DrawList();
        DrawAskingKey();
    }

    private void HandleOptions()
    {
        Event current = Event.current;
        if (heldOption != null)
        {
            Vector2 row = OptionCorner(Mathf.Max(0, options.IndexOf(heldOption) - optionsOffset));
            if (current.type == EventType.MouseDrag) heldOption.Hold(mouse - row);
            else if (current.type == EventType.MouseUp)
            {
                var let = heldOption;
                heldOption = null;
                let.Release(mouse - row);
                PlayerPrefs.Save();
            }
            // Nothing scrolls while a list is open.
            if (current.type is EventType.MouseDrag or EventType.MouseUp or EventType.ScrollWheel) current.Use();
            return;
        }
        optionScroll.Handle(ref optionsOffset, options.Count);
        if (current.type != EventType.MouseDown || current.button != 0) return;
        for (int row = 0; row < OptionRows && optionsOffset + row < options.Count; row++)
        {
            var option = options[optionsOffset + row];
            Vector2 at = mouse - OptionCorner(row);
            if (!new Rect(0f, 0f, Width - 32f, 82f).Contains(at) || !option.Bounds.Contains(at)) continue;
            current.Use();
            heldOption = option;
            option.Press(at);
            askingKey = option is KeyOption { Asking: not null } asking ? asking : null;
            return;
        }
    }
}
