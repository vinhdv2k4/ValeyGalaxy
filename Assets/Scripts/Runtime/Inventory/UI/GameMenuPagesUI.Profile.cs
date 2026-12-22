using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>ProfileMenu: one villager with their hearts, birthday and the log of the gifts whose taste is known.</summary>
public sealed partial class GameMenuPagesUI
{
    private const float ProfileWidth = 1280f, ProfileHeight = 720f, ScrollStep = 36f, WalkMs = 177f;
    // Relative to the menu's corner (SetupLayout).
    private static readonly Rect StatusBox = new(52f, 40f, 400f, 640f), SpriteBox = new(188f, 40f, 128f, 192f),
        GiftArea = new(577f, 208f, 554f, 442f), GiftRunner = new(1179f, 272f, 24f, 314f);
    /// <summary>ProfileMenu.itemCategories: null for the favourites, an empty list for all the rest.</summary>
    private static readonly (string Name, int[] Categories)[] GiftCategories =
    {
        ("Món {0} thích", null), ("Trái cây & rau củ", new[] { -75, -79 }), ("Sản phẩm động vật", new[] { -6, -5, -14, -18 }),
        ("Đồ thủ công", new[] { -26 }), ("Món ăn", new[] { -7 }), ("Đồ hái lượm", new[] { -80, -81, -23, -17 }), ("Cá", new[] { -4 }),
        ("Nguyên liệu", new[] { -27, -25 }), ("Khoáng vật & đá quý", new[] { -15, -12, -2 }), ("Linh tinh", Array.Empty<int>())
    };
    private static readonly (int Taste, string Name)[] TasteGroups =
        { (0, "Rất thích"), (2, "Thích"), (8, "Bình thường"), (4, "Không thích"), (6, "Ghét") };
    /// <summary>PlayHiddenEmote's animation: first frame, frames and time of each; Emily's first frame is drawn by lot.</summary>
    private static readonly Dictionary<string, (int First, int Count, float Ms)> HiddenEmotes = new()
    {
        ["Abigail"] = (16, 4, 200f), ["Alex"] = (16, 8, 170f), ["Caroline"] = (19, 1, 200f), ["Clint"] = (39, 1, 200f),
        ["Demetrius"] = (30, 2, 200f), ["Dwarf"] = (16, 4, 100f), ["Elliott"] = (33, 2, 800f), ["Emily"] = (16, 2, 300f),
        ["Evelyn"] = (20, 1, 200f), ["George"] = (16, 4, 400f), ["Gus"] = (18, 3, 200f), ["Haley"] = (26, 1, 200f),
        ["Harvey"] = (20, 2, 800f), ["Jas"] = (16, 4, 100f), ["Jodi"] = (16, 2, 200f), ["Kent"] = (16, 1, 200f),
        ["Krobus"] = (20, 4, 200f), ["Leah"] = (16, 4, 200f), ["Lewis"] = (24, 1, 170f), ["Linus"] = (22, 1, 200f),
        ["Marnie"] = (28, 4, 120f), ["Maru"] = (16, 8, 150f), ["Pam"] = (28, 2, 200f), ["Penny"] = (18, 2, 1000f),
        ["Pierre"] = (23, 1, 200f), ["Robin"] = (32, 2, 120f), ["Sam"] = (20, 2, 300f), ["Sandy"] = (16, 2, 200f),
        ["Sebastian"] = (16, 8, 180f), ["Shane"] = (28, 2, 500f), ["Vincent"] = (18, 2, 600f), ["Willy"] = (28, 4, 200f),
        ["Wizard"] = (16, 1, 170f)
    };

    private readonly MenuComponent profileClose = MenuComponent.CloseButton(0f, 0f, ProfileWidth),
        previousPerson = new(new Rect(100f, 146f, 48f, 44f), new Rect(352, 495, 12, 11)),
        nextPerson = new(new Rect(356f, 146f, 48f, 44f), new Rect(365, 495, 12, 11)),
        previousGifts = new(new Rect(492f, 112f, 48f, 44f), new Rect(352, 495, 12, 11)),
        nextGifts = new(new Rect(1168f, 112f, 48f, 44f), new Rect(365, 495, 12, 11)),
        giftsUp = new(new Rect(1169f, 208f, 44f, 48f), new Rect(421, 459, 11, 12)),
        giftsDown = new(new Rect(1169f, 602f, 44f, 48f), new Rect(421, 472, 11, 12));

    private string openProfile;
    private Texture2D letterTexture;
    private int giftCategory, printed, spriteFrame, spriteDirection, emilyPose;
    private float giftScroll, frameTimer, turnTimer, emoteTimer;
    private Vector2 entrance;
    private bool draggingGifts;

    private void OpenProfile(string name)
    {
        GameAudio.Play("bigSelect");
        giftCategory = 0;
        ShowProfile(name, new Vector2(0f, 4f));
    }

    private void ShowProfile(string name, Vector2 from)
    {
        openProfile = name;
        entrance = from;
        printed = 0;
        giftScroll = 0f;
        turnTimer = 2000f;
        emoteTimer = -1f;
        spriteDirection = 2;
        draggingGifts = false;
    }

    private void CloseProfile()
    {
        openProfile = null;
        GameAudio.Play("bigDeSelect");
    }

    /// <summary>Esc and the menu's key leave the profile, not the menu.</summary>
    internal bool CloseOpenProfile()
    {
        if (openProfile == null) return false;
        CloseProfile();
        return true;
    }

    /// <summary>ChangeCharacter: through the villagers already met, in the page's order.</summary>
    private void ChangePerson(int step)
    {
        string[] met = SocialNames().Where(HasMet).ToArray();
        if (met.Length == 0) return;
        int at = Array.IndexOf(met, openProfile);
        GameAudio.Play("smallSelect");
        ShowProfile(met[at < 0 ? 0 : (at + step + met.Length) % met.Length], new Vector2(Mathf.Sign(step) * -4f, 0f));
    }

    private void ChangeGifts(int step)
    {
        giftScroll = 0f;
        giftCategory = (giftCategory + step + GiftCategories.Length) % GiftCategories.Length;
        GameAudio.Play("shwip");
    }

    private void PlayHiddenEmote()
    {
        spriteDirection = 2;
        if ((online?.GetNpcFriendshipPoints(openProfile) ?? 0) / 250 >= 4)
        {
            emilyPose = UnityEngine.Random.Range(0, 4);
            GameAudio.Play("drumkit6");
            emoteTimer = 4000f;
        }
        else
        {
            turnTimer = 5000f;
            GameAudio.Play("Cowboy_Footstep");
        }
    }

    /// <summary>The gifts of the open category, by taste; stone counts only as object 390.</summary>
    private List<(string Name, List<int> Items)> GiftGroups()
    {
        var groups = new List<(string, List<int>)>();
        var known = (online == null ? null : online.GetNpcFriendship(openProfile))?.gifts ?? Array.Empty<StartupApiClient.NpcGiftLogRecord>();
        int[] categories = GiftCategories[giftCategory].Categories;
        bool Shown(StartupApiClient.NpcGiftLogRecord gift) => categories == null ? gift.taste is 0 or 2
            : categories.Length > 0 ? Array.IndexOf(categories, gift.category) >= 0
            : !GiftCategories.Any(other => other.Categories != null && Array.IndexOf(other.Categories, gift.category) >= 0);
        foreach (var (taste, name) in TasteGroups)
        {
            var items = known.Where(gift => gift.taste == taste && Shown(gift)).Select(gift => gift.item).ToList();
            if (items.Count > 0) groups.Add((name, items));
        }
        return groups;
    }

    /// <summary>PI_ItemList.HandleLayout and Draw: a name, then boxes of 32 px 4 px apart; gives where the next one starts.</summary>
    private float LayGifts(List<(string Name, List<int> Items)> groups, float y, bool draw, Vector2 at, ref int hovered)
    {
        float line = GameText.LineHeight(GameText.Face.Small);
        for (int i = 0; i < groups.Count; i++)
        {
            var (name, items) = groups[i];
            if (i > 0) y += line;
            if (draw) GameText.DrawAt(new Vector2(0f, y), name, GameText.Face.Small, shadow: GameText.Shadow.None);
            y += line;
            float x = 0f;
            foreach (int item in items)
            {
                if (x + 36f > GiftArea.width)
                {
                    x = 0f;
                    y += ScrollStep;
                }
                var box = new Rect(x, y, 32f, 32f);
                if (draw)
                {
                    StardewUiAtlas.DrawMenuTilesSprite(box, new Rect(64, 128, 64, 64));
                    StardewUiAtlas.DrawMenuTilesSprite(box, new Rect(128, 128, 64, 64));
                    StardewUiAtlas.DrawSheet(objectsTexture, box, ObjectSource(item));
                    if (IsInBag(item)) StardewUiAtlas.DrawCursorsSprite(new Rect(x + 21f, y + 19f, 11f, 13f), new Rect(268, 1436, 11, 13));
                    if (box.Contains(at)) hovered = item;
                }
                x += ScrollStep;
            }
            for (; draw && x + 36f <= GiftArea.width; x += ScrollStep)
            {
                StardewUiAtlas.DrawMenuTilesSprite(new Rect(x, y, 32f, 32f), new Rect(64, 896, 64, 64), new Color(1f, 1f, 1f, 0.5f));
                StardewUiAtlas.DrawMenuTilesSprite(new Rect(x, y, 32f, 32f), new Rect(128, 128, 64, 64));
            }
            y += 40f;
        }
        return y;
    }

    private bool IsInBag(int item) =>
        (Snapshot?.inventory ?? Array.Empty<OnlineStack>()).Any(stack => stack != null && stack.amount > 0 && ItemCatalogInfo.ObjectOf(stack.itemId).Index == item);

    private void DrawProfile()
    {
        StardewUiAtlas.DrawFade(0.4f);
        GUI.matrix *= Matrix4x4.Translate(new Vector2((int)(HudCanvas.Width / 2f - ProfileWidth / 2f), (int)(HudCanvas.Height / 2f - ProfileHeight / 2f)));
        mouse = Event.current.mousePosition;
        corner = BagCursor.ScreenCorner();
        var groups = GiftGroups();
        int hovered = -1;
        float most = LayGifts(groups, 0f, false, default, ref hovered) - GiftArea.height;
        giftScroll = Mathf.Clamp(giftScroll, 0f, Mathf.Max(0f, most));
        if (Event.current.type != EventType.Repaint)
        {
            HandleProfile(most);
            return;
        }
        AdvanceProfile();

        if (letterTexture == null) letterTexture = Resources.Load<Texture2D>("Cutscenes/letterBG");
        StardewUiAtlas.DrawSheet(letterTexture, new Rect(0f, 0f, ProfileWidth, ProfileHeight), new Rect(0, 0, 320, 180));
        StardewUiAtlas.DrawBox(StatusBox);
        DrawPerson();

        var friendship = online == null ? null : online.GetNpcFriendship(openProfile);
        string name = NpcNames.Of(openProfile);
        const float middle = 252f, giftMiddle = 854f;
        bool datable = DatableNpcs.Contains(openProfile), dating = friendship?.dating == true;
        DrawHearts(new Vector2(middle - 160f, 392f), (friendship?.points ?? 0) / 250, datable && !dating);
        // The empty scroll grows a letter a tick, then the name is on it.
        if (printed < name.Length) SpriteText.DrawScrollCentered(" ", middle, 296f, SpriteText.Width(name.Substring(0, printed)));
        else SpriteText.DrawScrollCentered(name, middle, 296f);
        if (friendship != null && friendship.birthdaySeason >= 0)
        {
            SpriteText.DrawCentered("Sinh nhật", middle, 448f);
            DrawCentered($"{friendship.birthdayDay} {SeasonName(friendship.birthdaySeason)}", middle, 496f, shadow: GameText.Shadow.None);
        }
        if (datable)
        {
            string status = DatingLabel(openProfile, dating).Trim('(', ')');
            SpriteText.DrawCentered("Tình trạng", middle, 560f);
            DrawCentered(char.ToUpper(status[0]) + status.Substring(1), middle, 608f, shadow: GameText.Shadow.None);
        }
        SpriteText.DrawScrollCentered("Nhật ký tặng quà", giftMiddle, 32f);
        SpriteText.DrawCentered(string.Format(GiftCategories[giftCategory].Name, name), giftMiddle, 112f);

        GUI.BeginGroup(GiftArea);
        LayGifts(groups, -giftScroll, true, GiftArea.Contains(mouse) ? mouse - GiftArea.position : new Vector2(-1f, -1f), ref hovered);
        GUI.EndGroup();
        if (most > 0f)
        {
            StardewUiAtlas.DrawTextureBox(GiftRunner, StardewUiAtlas.Cursors, new Rect(403, 383, 6, 6), Color.white, 4f, false);
            StardewUiAtlas.DrawCursorsSprite(GiftBar(most), new Rect(435, 463, 6, 10));
        }
        if (groups.Count == 0)
            DrawCentered("Chưa tặng món quà nào", GiftArea.center.x, GiftArea.center.y, GameText.Face.Small, GameText.Shadow.None);

        foreach (var button in new[] { previousGifts, nextGifts, previousPerson, nextPerson })
        {
            button.Hover(mouse, ticks, 0.6f);
            button.Draw();
        }
        foreach (var arrow in new[] { giftsUp, giftsDown })
        {
            arrow.Hover(mouse, ticks);
            if (most > 0f) arrow.Draw();
        }
        profileClose.Hover(mouse, ticks, 0.5f);
        profileClose.Draw();
        if (hovered >= 0 && online != null) ItemTooltip.Draw(online.ResolveItem(ItemCatalogInfo.ObjectId(hovered)), corner.x, corner.y);
    }

    private static string SeasonName(int season) => season switch { 0 => "Mùa xuân", 1 => "Mùa hè", 2 => "Mùa thu", _ => "Mùa đông" };

    private Rect GiftBar(float most) =>
        new(GiftRunner.x, (int)Mathf.Lerp(GiftRunner.y, GiftRunner.yMax - 40f, giftScroll / Mathf.Max(1f, most)), 24f, 40f);

    private void HandleProfile(float most)
    {
        Event current = Event.current;
        if (current.type == EventType.MouseUp) draggingGifts = false;
        int wheel = Wheel();
        if (wheel != 0) { ScrollGifts(wheel * ScrollStep, most, "shwip"); return; }
        if (current.type == EventType.MouseDrag && draggingGifts) { FollowGifts(most); current.Use(); return; }
        if (current.type != EventType.MouseDown || current.button > 1) return;
        current.Use();
        if (most > 0f && GiftBar(most).Contains(mouse)) draggingGifts = true;
        else if (most > 0f && GiftRunner.Contains(mouse)) FollowGifts(most);
        if (profileClose.Contains(mouse)) CloseProfile();
        else if (previousGifts.Contains(mouse)) ChangeGifts(-1);
        else if (nextGifts.Contains(mouse)) ChangeGifts(1);
        else if (previousPerson.Contains(mouse)) ChangePerson(-1);
        else if (nextPerson.Contains(mouse)) ChangePerson(1);
        else if (giftsDown.Contains(mouse)) ScrollGifts(ScrollStep, most, "shwip");
        else if (giftsUp.Contains(mouse)) ScrollGifts(-ScrollStep, most, "shwip");
        else if (SpriteBox.Contains(mouse)) PlayHiddenEmote();
    }

    private void FollowGifts(float most) =>
        ScrollGifts(Mathf.Round((mouse.y - GiftRunner.y) / GiftRunner.height * most / ScrollStep) * ScrollStep - giftScroll, most, "shiny4");

    private void ScrollGifts(float step, float most, string sound)
    {
        if (most <= 0f) return;
        float before = giftScroll;
        giftScroll = Mathf.Clamp(giftScroll + step, 0f, most);
        if (giftScroll != before) GameAudio.Play(sound);
    }

    private void UpdateProfileKeys()
    {
        var pad = Gamepad.current;
        if (pad == null) return;
        if (pad.selectButton.wasPressedThisFrame) PlayHiddenEmote();
        if (pad.leftShoulder.wasPressedThisFrame) ChangePerson(-1);
        if (pad.rightShoulder.wasPressedThisFrame) ChangePerson(1);
        if (pad.leftTrigger.wasPressedThisFrame) ChangeGifts(-1);
        if (pad.rightTrigger.wasPressedThisFrame) ChangeGifts(1);
    }

    /// <summary>ProfileMenu.update: the villager walks in, then turns every two seconds, or shows their own animation.</summary>
    private void AdvanceProfile()
    {
        float ms = ticks * 1000f / 60f;
        if (ticks > 0f) printed++;
        entrance.x = Mathf.MoveTowards(entrance.x, 0f, 0.25f * ticks);
        entrance.y = Mathf.MoveTowards(entrance.y, 0f, 0.25f * ticks);
        if (emoteTimer > 0f)
        {
            emoteTimer -= ms;
            if (emoteTimer <= 0f)
            {
                emoteTimer = -1f;
                spriteDirection = 2;
                turnTimer = 2000f;
            }
        }
        else if (turnTimer > 0f && (turnTimer -= ms) <= 0f)
        {
            turnTimer = 2000f;
            spriteDirection = (spriteDirection + 1) % 4;
        }

        int first, count = 4;
        float interval = WalkMs;
        bool walking = entrance != Vector2.zero;
        if (!walking && emoteTimer > 0f && HiddenEmotes.TryGetValue(openProfile, out var emote))
            (first, count, interval) = (openProfile == "Emily" ? 16 + emilyPose * 2 : emote.First, emote.Count, emote.Ms);
        else
        {
            int direction = !walking ? spriteDirection : entrance.x < 0f ? 1 : entrance.x > 0f ? 3 : entrance.y > 0f ? 0 : 2;
            first = direction switch { 0 => 8, 1 => 4, 2 => 0, _ => 12 };
        }
        if (spriteFrame < first || spriteFrame >= first + count) spriteFrame = first + (count == 4 ? spriteFrame % 4 : 0);
        frameTimer += ms;
        if (frameTimer <= interval) return;
        frameTimer = 0f;
        spriteFrame = first + (spriteFrame - first + 1) % count;
    }

    private void DrawPerson()
    {
        bool night = (FarmDayClock.Instance?.TimeOfDay ?? 600) >= 1900;
        Texture2D picture = characterSheet == null ? null : characterSheet.Background(night), sheet = VillagerSheet(openProfile);
        if (picture != null) StardewUiAtlas.DrawSheet(picture, new Rect(188f, 72f, 128f, 192f), new Rect(0, 0, picture.width, picture.height));
        if (sheet == null) return;
        int height = openProfile is "Krobus" or "Dwarf" ? 24 : 32;
        var source = new Rect(spriteFrame % 4 * 16, spriteFrame / 4 * height, 16, height);
        if (source.yMax > sheet.height) source.y = 0f;
        StardewUiAtlas.DrawSheet(sheet, new Rect(220f + entrance.x * 4f, 104f + (32 - height) * 4f + entrance.y * 4f, 64f, height * 4f), source);
    }
}
