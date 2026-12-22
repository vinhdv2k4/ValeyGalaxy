using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>
/// CharacterCustomization for a new game: the farmer, his names, the pet, the colours and the farm, 712x792 in HUD
/// pixels with the frame starting 64 px down. Only the riverland farm exists on the server; the others are locked.
/// </summary>
internal sealed class StartupCharacterScreen : MonoBehaviour
{
    private const float MenuWidth = 712f, MenuHeight = 792f;
    private const int HairCount = 74, ShirtCount = 112, PantsCount = 4, SkinCount = 24;
    private const GameText.Face Small = GameText.Face.Small;
    private static readonly Dictionary<string, Sprite> CursorSprites = new();
    private static readonly Color[] Rainbow = BuildRainbow();

    private static readonly string[] FarmNames =
        { "nông trại thường", "nông trại ven sông", "nông trại rừng", "nông trại đồi", "nông trại hoang dã", "nông trại bốn góc", "nông trại bãi biển" };

    /// <summary>ColorPicker: hue, saturation and value from 0 to 100, on three bars of 128x20.</summary>
    private sealed class Picker
    {
        internal readonly int[] Bars = new int[3];
        internal Rect Bounds;

        internal Color Colour => Color.HSVToRGB(Bars[0] % 100 / 100f, Bars[1] / 100f, Bars[2] / 100f);

        internal void Set(Color32 colour)
        {
            Color.RGBToHSV(colour, out float hue, out float saturation, out float value);
            Bars[0] = (int)(hue * 100f);
            Bars[1] = (int)(saturation * 100f);
            Bars[2] = (int)(value * 100f);
        }

        internal void Move(int bar, float x) => Bars[bar] = (int)((Mathf.Clamp(x, Bounds.x, Bounds.xMax - 1f) - Bounds.x) / Bounds.width * 100f);

        internal void Draw()
        {
            for (int bar = 0; bar < 3; bar++)
            {
                float middle = Bounds.y + bar * 20f + 10f;
                for (int i = 0; i < 24; i++)
                    Fill(new Rect(Bounds.x + 5f * i, middle - 2f, 5f, 4f), bar == 0 ? Rainbow[i]
                        : bar == 1 ? Color.HSVToRGB(Bars[0] % 100 / 100f, i / 24f, Bars[2] / 100f)
                        : Color.HSVToRGB(Bars[0] % 100 / 100f, Bars[1] / 100f, i / 24f));
                StardewUiAtlas.DrawCursorsSprite(new Rect(Bounds.x + (int)(Bars[bar] / 100f * Bounds.width) - 16f, middle - 9f, 32f, 32f),
                    new Rect(64, 256, 32, 32));
                GameText.DrawAt(new Vector2(Bounds.xMax + 8f, middle - 10f), Bars[bar].ToString(), Small);
            }
        }
    }

    /// <summary>TextBox with its 192x48 picture and the small font.</summary>
    private sealed class Field
    {
        internal string Text = "";
        internal int MaxLength = 24;
        internal bool Selected;
        internal Rect Bounds;
    }

    internal Action<CreatedFarmer> Confirmed;
    internal Action Left;
    /// <summary>What the server said, under the menu.</summary>
    internal string Message = "";
    internal bool Busy;

    private readonly MenuTicks clock = new();
    private readonly Field farmerName = new(), farmName = new(), favorite = new() { MaxLength = 32 };
    private readonly Picker eyes = new(), hairColour = new(), pantsColour = new();
    private readonly Dictionary<string, (MenuComponent Prev, MenuComponent Next)> arrows = new();
    private readonly MenuComponent random = new(default, new Rect(381, 361, 10, 10)), male = new(default, new Rect(128, 192, 16, 16)),
        female = new(default, new Rect(144, 192, 16, 16)), ok = new(default, new Rect(128, 256, 64, 64), 1f),
        skip = new(default, new Rect(227, 425, 9, 9));
    private readonly MenuComponent[] farms = new MenuComponent[7];
    private readonly TitleBackButton back = new();
    private readonly FarmerLook look = new();
    private Texture2D background, box;
    private string takenName;
    private int skin, hair, pet, petBreed, facing, timesRandom, openedFrame;
    private bool skipIntro, bodyChanged;
    private Color32 eyeColour;
    private Picker dragged;
    private int draggedBar;
    private float dragWait;

    /// <summary>getSourceRectForStandardTileSheet of Cursors, eleven tiles of 64 px across.</summary>
    private static Rect CursorTile(int index) => new(index % 11 * 64, index / 11 * 64, 64, 64);

    private static Color[] BuildRainbow()
    {
        var colours = new Color[24];
        for (int i = 0; i < colours.Length; i++) colours[i] = Color.HSVToRGB(i / 24f, 0.9f, 0.9f);
        return colours;
    }

    private void Awake()
    {
        enabled = false;
        foreach (string name in new[] { "Direction", "Skin", "Hair", "Shirt", "Pants", "Accessory", "Pet" })
            arrows[name] = (new MenuComponent(default, CursorTile(44), 1f), new MenuComponent(default, CursorTile(33), 1f));
        for (int i = 0; i < farms.Length; i++)
            farms[i] = new MenuComponent(default, i < 5 ? new Rect(i * 22, 324, 22, 20) : new Rect((i - 5) * 22, 345, 22, 20));
        background = Resources.Load<Texture2D>("Startup/daybg_0");
        box = Resources.Load<Texture2D>("Startup/TextBox");
    }

    /// <summary>Game1.resetPlayer: the farmer everyone starts from.</summary>
    internal void Open()
    {
        farmerName.Text = farmName.Text = favorite.Text = Message = "";
        farmerName.Selected = farmName.Selected = favorite.Selected = false;
        takenName = null;
        skin = hair = pet = petBreed = timesRandom = 0;
        facing = 2;
        skipIntro = Busy = false;
        look.Female = false;
        look.Shirt = look.Pants = 0;
        look.Accessory = -1;
        SetColours(new Color32(122, 68, 52, 255), new Color32(193, 90, 50, 255), new Color32(46, 85, 183, 255));
        dragged = null;
        openedFrame = Time.frameCount;
        enabled = true;
    }

    private void SetColours(Color32 eye, Color32 hairTint, Color32 pantsTint)
    {
        eyeColour = eye;
        eyes.Set(eye);
        look.HairColor = hairTint;
        hairColour.Set(hairTint);
        look.PantsColor = pantsTint;
        pantsColour.Set(pantsTint);
        bodyChanged = true;
    }

    internal void Close() => enabled = false;

    private void OnDestroy() => look.DestroyBody();

    /// <summary>Farmer names are unique on the server: the refused one stays red until it is changed.</summary>
    internal void MarkNameTaken(string name) => takenName = NameKey(name);

    /// <summary>Same comparison as the server: ignoring case and extra spaces.</summary>
    private static string NameKey(string name) =>
        string.Join(" ", (name ?? "").Normalize().Split((char[])null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    private bool NameValid => !string.IsNullOrWhiteSpace(farmerName.Text) && (takenName == null || NameKey(farmerName.Text) != takenName);
    private bool CanLeave => !Busy && NameValid && !string.IsNullOrWhiteSpace(farmName.Text) && !string.IsNullOrWhiteSpace(favorite.Text);

    private void Update()
    {
        if (UnityEngine.InputSystem.Gamepad.current?.buttonEast.wasPressedThisFrame == true && !Busy) Leave();
    }

    private void Leave()
    {
        if (Time.frameCount == openedFrame) return;
        Left?.Invoke();
    }

    private void OnGUI()
    {
        Matrix4x4 previous = HudCanvas.Begin(-60);
        try { DrawMenu(); }
        finally { HudCanvas.End(previous); }
    }

    private void DrawMenu()
    {
        float x = (int)(HudCanvas.Width / 2f) - 356f, y = (int)(HudCanvas.Height / 2f) - 428f;
        // Inside the border: 16 + 40 to the right, 40 + 96 down.
        float left = x + 56f, top = y + 136f;
        Place(x, y, left, top);
        float ticks = clock.Next();
        Vector2 mouse = Event.current.mousePosition;

        back.Draw(mouse, ticks);
        StardewUiAtlas.DrawGameMenuFrame(new Rect(x, y + 64f, MenuWidth, MenuHeight - 64f));
        var portrait = new Rect(x + 104f, top - 16f, 128f, 192f);
        if (background != null) StardewUiAtlas.DrawSheet(background, portrait, new Rect(0, 0, background.width, background.height));
        DrawGender(male, !look.Female);
        DrawGender(female, look.Female);
        foreach (var (prev, _) in arrows.Values) prev.Draw();
        DrawLabels(left, top);
        foreach (var (_, next) in arrows.Values) next.Draw();
        DrawFarms();
        StardewUiAtlas.DrawCursorsSprite(new Rect(left + 432f, top + 176f, 64f, 64f), new Rect(160 + pet * 48 + petBreed * 16, 208, 16, 16));
        ok.Draw();
        if (!CanLeave) ok.Draw(new Color(0f, 0f, 0f, 0.5f));
        hairColour.Draw();
        pantsColour.Draw();
        eyes.Draw();
        DrawField(farmerName);
        DrawField(favorite);
        DrawField(farmName);
        skip.Source.x = skipIntro ? 236f : 227f;
        skip.Draw();
        GameText.DrawAt(new Vector2(skip.Bounds.xMax + 8f, skip.Bounds.y + 8f), "Bỏ qua mở đầu", Small);
        random.Draw();
        DrawFarmer(new Vector2(portrait.center.x - 32f, portrait.yMax - 160f));
        DrawMessage(x, y);

        Hover(mouse, ticks);
        if (Busy || Time.frameCount == openedFrame) return;
        Drag(mouse, ticks);
        if (Event.current.type == EventType.MouseDown && Event.current.button == 0) Click(mouse);
        else TypeInto();
    }

    private void Place(float x, float y, float left, float top)
    {
        farmerName.Bounds = new Rect(left + 320f, top - 16f, 192f, 48f);
        farmName.Bounds = new Rect(left + 320f, top + 48f, 192f, 48f);
        favorite.Bounds = new Rect(left + 320f, top + 112f, 192f, 48f);
        random.Bounds = new Rect(x + 48f, y + 120f, 40f, 40f);
        male.Bounds = new Rect(left + 40f, top + 192f, 64f, 64f);
        female.Bounds = new Rect(left + 120f, top + 192f, 64f, 64f);
        ok.Bounds = new Rect(x + 592f, y + 672f, 64f, 64f);
        skip.Bounds = new Rect(left + 272f, top + 472f, 36f, 36f);
        eyes.Bounds = new Rect(left + 368f, top + 256f, 128f, 60f);
        hairColour.Bounds = new Rect(left + 368f, top + 324f, 128f, 60f);
        pantsColour.Bounds = new Rect(left + 368f, top + 392f, 128f, 60f);
        void Pair(string name, float leftX, float rightX, float at)
        {
            arrows[name].Prev.Bounds = new Rect(leftX, at, 64f, 64f);
            arrows[name].Next.Bounds = new Rect(rightX, at, 64f, 64f);
        }
        Pair("Direction", x + 72f, x + 200f, top + 128f);
        Pair("Pet", left + 368f, left + 496f, top + 176f);
        // The left arrow stands 20 px further out, as for the languages with long words.
        string[] rows = { "Skin", "Hair", "Shirt", "Pants", "Accessory" };
        for (int i = 0; i < rows.Length; i++) Pair(rows[i], left - 4f, left + 144f, top + 256f + 68f * i);
        for (int i = 0; i < farms.Length; i++) farms[i].Bounds = new Rect(x + MenuWidth + 12f, y + 128f + 88f * i, 88f, 80f);
    }

    private void DrawGender(MenuComponent button, bool chosen)
    {
        button.Draw();
        if (chosen) StardewUiAtlas.DrawCursorsSprite(button.Bounds, CursorTile(34));
    }

    private void DrawLabels(float left, float top)
    {
        void Label(float x, float y, string text, bool filled = true) =>
            GameText.DrawAt(new Vector2(left + x, top + y), text, Small, filled ? null : Color.red);
        Label(212f, -8f, "Tên", NameValid);
        Label(212f, 48f, "Tên\nnông trại", !string.IsNullOrWhiteSpace(farmName.Text));
        Label(212f, 112f, "Thứ\nyêu thích", !string.IsNullOrWhiteSpace(favorite.Text));
        Label(216f, 184f, "Thú cưng\nyêu thích");
        Label(216f, 272f, "Màu mắt:");
        Label(216f, 340f, "Màu tóc:");
        Label(216f, 408f, "Màu quần:");
        (string, int)[] rows =
        {
            ("Da", skin + 1), ("Tóc", hair + 1), ("Áo", look.Shirt + 1), ("Quần", look.Pants + 1), ("Phụ kiện", look.Accessory + 2)
        };
        for (int i = 0; i < rows.Length; i++)
        {
            var (name, value) = rows[i];
            float centre = left + 99f, y = top + 272f + 68f * i;
            GameText.DrawAt(new Vector2(centre - GameText.Measure(name, Small) / 2f, y), name, Small);
            GameText.DrawAt(new Vector2(centre - GameText.Measure(value.ToString(), Small) / 2f, y + 32f), value.ToString(), Small);
        }
    }

    private void DrawFarms()
    {
        Rect first = farms[0].Bounds;
        StardewUiAtlas.DrawTextureBox(new Rect(first.x - 16f, first.y - 20f, 120f, 652f), StardewUiAtlas.MenuTiles,
            StardewUiAtlas.MenuBoxSourceRect, Color.white, 1f);
        for (int i = 0; i < farms.Length; i++)
        {
            bool chosen = i == 1;
            farms[i].Draw(chosen ? Color.white : new Color(0f, 0f, 0f, 0.5f));
            Rect at = farms[i].Bounds;
            if (chosen)
                StardewUiAtlas.DrawTextureBox(new Rect(at.x, at.y - 4f, at.width, at.height + 8f), StardewUiAtlas.Cursors,
                    new Rect(375, 357, 3, 3), Color.white, 4f, false);
            else StardewUiAtlas.DrawCursorsSprite(new Rect(at.center.x - 12f, at.center.y - 8f, 28f, 32f), new Rect(107, 442, 7, 8));
        }
    }

    private void DrawField(Field field)
    {
        StardewUiAtlas.DrawSheet(box, field.Bounds, new Rect(0, 0, 192, 48));
        GameText.DrawAt(new Vector2(field.Bounds.x + 16f, field.Bounds.y + 12f), field.Text, Small);
        if (field.Selected && Time.unscaledTime % 1f >= 0.5f)
            Fill(new Rect(field.Bounds.x + 18f + (int)GameText.Measure(field.Text, Small), field.Bounds.y + 8f, 4f, 32f), GameText.TextColor);
    }

    private void DrawFarmer(Vector2 at)
    {
        if (Event.current.type != EventType.Repaint) return;
        if (bodyChanged)
        {
            bodyChanged = false;
            look.DestroyBody();
            look.Body = FarmerSpriteCatalog.Load()?.RecolorBody(look.Female ? 1 : 0, skin, eyeColour);
        }
        look.Hair = HairStyle;
        FarmerPortrait.Draw(look, at, facing);
    }

    // hairstyles.png holds 0 to 55, hairstyles2.png 100 to 117.
    private int HairStyle => hair >= 56 ? hair + 44 : hair;

    private void DrawMessage(float x, float y)
    {
        if (string.IsNullOrEmpty(Message)) return;
        string text = string.Join("\n", GameText.Wrap(Message, MenuWidth - 32f, Small));
        Vector2 size = GameText.HoverSize(text, Small);
        GameText.DrawHoverBox(new Rect(x + (MenuWidth - size.x) / 2f, Mathf.Min(y + MenuHeight + 8f, HudCanvas.Height - size.y), size.x, size.y), text, Small, 1f);
    }

    private void Hover(Vector2 mouse, float ticks)
    {
        foreach (var (prev, next) in arrows.Values)
        {
            prev.Hover(mouse, ticks, 0.1f, 0.02f);
            next.Hover(mouse, ticks, 0.1f, 0.02f);
        }
        male.Hover(mouse, ticks, 0.5f, 0.05f);
        female.Hover(mouse, ticks, 0.5f, 0.05f);
        ok.Hover(mouse, ticks, CanLeave ? 0.1f : 0f, 0.02f);
        // Asked twice a frame in the original.
        random.Hover(mouse, ticks, 0.25f, 0.08f);
        skip.Hover(mouse, ticks);
        for (int i = 0; i < farms.Length; i++)
        {
            if (!farms[i].Hover(mouse, ticks, i == 1 ? 0.1f : 0f, 0.02f)) continue;
            if (i == 1)
                GameText.DrawTooltip("Nông trại ven sông", string.Join("\n", GameText.Wrap(
                    "Nông trại của bạn trải trên nhiều hòn đảo và bờ sông đẹp như tranh. Dưới nước ở đây thường gặp cá hơn.", 256f, Small)),
                    HudCanvas.Width, HudCanvas.Height);
            else
                GameText.DrawHoverText(string.Join("\n", GameText.Wrap("Máy chủ này không có " + FarmNames[i] + ".", 256f, Small)), Small,
                    HudCanvas.Width, HudCanvas.Height);
        }
    }

    private void Drag(Vector2 mouse, float ticks)
    {
        if (dragged == null || Event.current.type != EventType.Repaint) return;
        if (UnityEngine.InputSystem.Mouse.current?.leftButton.isPressed != true) { dragged = null; return; }
        // colorPickerTimer: a held bar follows the mouse every 100 ms.
        dragWait -= ticks * 1000f / 60f;
        if (dragWait > 0f) return;
        dragWait = 100f;
        dragged.Move(draggedBar, mouse.x);
        TakeColour(dragged);
    }

    private void TakeColour(Picker picker)
    {
        if (picker == hairColour) look.HairColor = picker.Colour;
        else if (picker == pantsColour) look.PantsColor = picker.Colour;
        else if ((Color)eyeColour != picker.Colour)
        {
            eyeColour = picker.Colour;
            bodyChanged = true;
        }
    }

    private void Click(Vector2 mouse)
    {
        if (back.Contains(mouse))
        {
            Event.current.Use();
            Leave();
            return;
        }
        if (male.Contains(mouse) || female.Contains(mouse))
        {
            bool woman = female.Contains(mouse);
            look.Female = woman;
            hair = woman ? 16 : 0;
            bodyChanged = true;
            GameAudio.Play("coin");
            Press(woman ? female : male, 0.5f, 3.5f);
        }
        if (farms[1].Contains(mouse))
        {
            GameAudio.Play("coin");
            Press(farms[1], 0.5f, 3.5f);
        }
        foreach (var (name, pair) in arrows)
        {
            if (pair.Prev.Contains(mouse)) { Change(name, -1); Press(pair.Prev, 0.25f, 0.75f); }
            if (pair.Next.Contains(mouse)) { Change(name, 1); Press(pair.Next, 0.25f, 0.75f); }
        }
        if (ok.Contains(mouse) && CanLeave)
        {
            Press(ok, 0.25f, 0.75f);
            Event.current.Use();
            Confirm();
            return;
        }
        foreach (Picker picker in new[] { hairColour, pantsColour, eyes })
        {
            if (!picker.Bounds.Contains(mouse)) continue;
            dragged = picker;
            draggedBar = Mathf.Clamp((int)((mouse.y - picker.Bounds.y) / 20f), 0, 2);
            picker.Move(draggedBar, mouse.x);
            TakeColour(picker);
            break;
        }
        foreach (Field field in new[] { farmerName, farmName, favorite }) field.Selected = field.Bounds.Contains(mouse);
        if (skip.Contains(mouse))
        {
            GameAudio.Play("drumkit6");
            skipIntro = !skipIntro;
        }
        if (random.Contains(mouse)) Randomize();
        Event.current.Use();
    }

    private static void Press(MenuComponent button, float by, float least) => button.Scale = Mathf.Max(least, button.Scale - by);

    private void Change(string name, int by)
    {
        static int Turn(int value, int by, int count) => (value + by + count) % count;
        switch (name)
        {
            case "Direction":
                facing = Turn(facing, -by, 4);
                GameAudio.Play("pickUpItem");
                break;
            case "Skin":
                skin = Turn(skin, by, SkinCount);
                bodyChanged = true;
                GameAudio.Play("skeletonStep");
                break;
            case "Hair":
                hair = Turn(hair, by, HairCount);
                GameAudio.Play("grassyStep");
                break;
            case "Shirt":
                look.Shirt = Turn(look.Shirt, by, ShirtCount);
                GameAudio.Play("coin");
                break;
            case "Pants":
                look.Pants = Turn(look.Pants, by, PantsCount);
                GameAudio.Play("coin");
                break;
            case "Accessory":
                look.Accessory = Turn(look.Accessory + 1, by, 20) - 1;
                GameAudio.Play("purchase");
                break;
            case "Pet":
                petBreed += by;
                if (petBreed is < 0 or > 2)
                {
                    petBreed = petBreed < 0 ? 2 : 0;
                    pet = 1 - pet;
                }
                GameAudio.Play("coin");
                break;
        }
    }

    private void Randomize()
    {
        string[] cues = { "drumkit1", "dirtyHit", "axchop", "hoeHit", "fishSlap", "drumkit6", "drumkit5", "drumkit6", "junimoMeep1", "coin", "axe", "hammer", "drumkit2", "drumkit4", "drumkit3" };
        GameAudio.Play(timesRandom++ > 0 ? cues[Random.Range(0, cues.Length)] : "drumkit6");
        // No beards for a woman.
        look.Accessory = Random.value < 0.33f ? Random.Range(look.Female ? 6 : 0, 19) : -1;
        hair = look.Female ? Random.Range(16, 32) : Random.Range(0, 16);
        Color32 hairTint = RandomColour(0.5f);
        look.Shirt = Random.Range(0, ShirtCount);
        skin = Random.value < 0.25f ? Random.Range(0, SkinCount) : Random.Range(0, 6);
        Color32 pantsTint = RandomColour(0.5f);
        SetColours(RandomColour(1f), hairTint, pantsTint);
        random.Scale = 3.5f;
    }

    /// <summary>Any colour, halved with a chance, and each part of it made dark half the time.</summary>
    private static Color32 RandomColour(float halved)
    {
        int divide = Random.value < halved ? 2 : 1;
        byte Part(int value) => (byte)(Random.value < 0.5f ? Random.Range(15, 50) : value / divide);
        return new Color32(Part(Random.Range(25, 254)), Part(Random.Range(25, 254)), Part(Random.Range(25, 254)), 255);
    }

    private void TypeInto()
    {
        Event current = Event.current;
        if (current.type != EventType.KeyDown) return;
        if (current.keyCode == KeyCode.Tab || current.character == '\t')
        {
            // The key and its character come as two events.
            if (current.keyCode == KeyCode.Tab)
            {
                Field next = farmerName.Selected ? farmName : farmName.Selected ? favorite : farmerName;
                farmerName.Selected = farmName.Selected = favorite.Selected = false;
                next.Selected = true;
            }
            current.Use();
            return;
        }
        Field field = farmerName.Selected ? farmerName : farmName.Selected ? farmName : favorite.Selected ? favorite : null;
        if (field == null) return;
        if ((current.control || current.command) && current.keyCode == KeyCode.V)
        {
            foreach (char pasted in GUIUtility.systemCopyBuffer ?? "")
                if (!char.IsControl(pasted) && pasted is not ('"' or '$') && field.Text.Length < field.MaxLength &&
                    GameText.Measure(field.Text + pasted, Small) <= field.Bounds.width - 21f) field.Text += pasted;
            current.Use();
            return;
        }
        NamingWidgets.Type(ref field.Text, Small, field.Bounds.width, field.MaxLength);
    }

    private void Confirm()
    {
        // TitleMenu.createdNewCharacter, then optionButtonClick's own sound.
        GameAudio.Play("smallSelect");
        GameAudio.Play("coin");
        Confirmed?.Invoke(new CreatedFarmer
        {
            name = farmerName.Text.Trim(), farmName = farmName.Text.Trim(), favoriteThing = favorite.Text.Trim(),
            gender = look.Female ? 1 : 0, hair = HairStyle, skin = skin, shirt = look.Shirt, pants = look.Pants, farmType = 1,
            accessory = look.Accessory, pet = pet, petBreed = petBreed,
            hairColorRgb = FarmerSpriteCatalog.EncodeColor(look.HairColor), eyeColorRgb = FarmerSpriteCatalog.EncodeColor(eyeColour),
            pantsColorRgb = FarmerSpriteCatalog.EncodeColor(look.PantsColor),
            introMode = skipIntro ? FarmerIntroMode.Skip : FarmerIntroMode.Watch
        });
    }

    private static void Fill(Rect at, Color colour)
    {
        if (Event.current.type != EventType.Repaint) return;
        Color previous = GUI.color;
        GUI.color = colour;
        GUI.DrawTexture(at, Texture2D.whiteTexture);
        GUI.color = previous;
    }

    /// <summary>A piece of Cursors as a sprite, kept for the next time it is asked for.</summary>
    public static Sprite CropCursors(int x, int y, int width, int height)
    {
        Texture2D atlas = StardewUiAtlas.Cursors;
        if (atlas == null) return null;
        string key = $"{x},{y},{width},{height}";
        if (CursorSprites.TryGetValue(key, out Sprite cached) && cached != null) return cached;
        Sprite sprite = Sprite.Create(atlas, new Rect(x, atlas.height - y - height, width, height), new Vector2(0.5f, 0.5f), 16f, 0,
            SpriteMeshType.FullRect);
        CursorSprites[key] = sprite;
        return sprite;
    }
}
