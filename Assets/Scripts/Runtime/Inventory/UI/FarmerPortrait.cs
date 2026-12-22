using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>What FarmerRenderer needs to draw a farmer: the recoloured body and the clothes. Dispose of it when it made its own body.</summary>
internal sealed class FarmerLook
{
    internal Texture2D Body;
    internal Color SkinColor = Color.white, HairColor = Color.white, PantsColor = Color.white;
    internal int Hair, Shirt, Pants, Accessory = -1, Skin;
    internal Color EyeColor = Color.white;
    internal bool Female;
    /// <summary>The row of shoeColors: Farmer.changeShoeColor(2) without boots, else the boots' own (Boots.indexInColorSheet).</summary>
    internal int Shoes = BareShoes;
    internal const int BareShoes = 2;
    private (int Skin, Color Eyes, int Hair, int Shoes, int Shirt, bool Female) painted;

    /// <summary>A farmer as saved, with a body of its own.</summary>
    internal static FarmerLook Of(CreatedFarmer farmer)
    {
        var look = new FarmerLook
        {
            EyeColor = FarmerSpriteCatalog.DecodeColor(farmer.eyeColorRgb, PlayerAppearance.OldEyeColor(farmer.eyeColor)),
            HairColor = FarmerSpriteCatalog.DecodeColor(farmer.hairColorRgb, PlayerAppearance.OldHairColor(farmer.hairColor)),
            PantsColor = FarmerSpriteCatalog.DecodeColor(farmer.pantsColorRgb, Color.white),
            Hair = farmer.hair, Shirt = farmer.shirt, Pants = farmer.pants, Accessory = Mathf.Clamp(farmer.accessory, -1, 18),
            Skin = Mathf.Clamp(farmer.skin, 0, 23), Female = farmer.gender == 1
        };
        look.Repaint();
        return look;
    }

    /// <summary>FarmerRenderer.executeRecolorActions: a new body when the skin, eyes, hair, shoes or shirt changed. True when it was made.</summary>
    internal bool Repaint()
    {
        var wanted = (Skin, EyeColor, Hair, Shoes, Shirt, Female);
        if (Body != null && painted == wanted) return false;
        DestroyBody();
        painted = wanted;
        Body = FarmerSpriteCatalog.Load()?.RecolorBody(Female ? 1 : 0, Skin, EyeColor, Hair, Shoes, Shirt);
        return true;
    }

    internal void DestroyBody()
    {
        if (Body != null) UnityEngine.Object.Destroy(Body);
        Body = null;
    }
}

/// <summary>
/// FarmerRenderer for menus (isDrawingForUI): the farmer standing, 16x32 art at 4x with the worn hat, and
/// drawMiniPortrat, the head alone.
/// </summary>
internal static class FarmerPortrait
{
    // FarmerRenderer.hairstyleHatOffset.
    private static readonly int[] HatOffset = { 0, 0, 0, 4, 0, 0, 3, 0, 4, 0, 0, 0, 0, 0, 0, 0 };
    /// <summary>Color.DarkBlue * 0.3f, drawn over the farmer from 19:00.</summary>
    private static readonly Color Night = new(0f, 0f, 139f / 255f, 0.3f);

    // Data/hats: hats that show the whole hair, hats that hide it, and those moved for the hair style.
    private static readonly HashSet<int> FullHair = new()
        { 8, 9, 10, 11, 12, 13, 14, 21, 22, 24, 26, 29, 30, 31, 32, 44, 49, 56, 66, 67, 77, 84, 88, 89 };
    private static readonly HashSet<int> NoHair = new() { 46, 48, 50, 51, 52, 80, 86, 92 };
    private static readonly HashSet<int> MovedByHair = new() { 11, 12, 13, 14, 21, 22, 29, 30, 49, 77 };
    // Farmer.getHair under a hat, and HairData's covered styles.
    private static readonly HashSet<int> KeptUnderHat = new()
    {
        1, 5, 6, 9, 11, 17, 20, 23, 24, 25, 27, 28, 29, 30, 32, 33, 34, 36, 39, 41, 43, 44, 45, 46, 47, 50, 51, 52, 53, 54, 55
    };
    private static readonly Dictionary<int, int> Covered = new()
    {
        [3] = 11, [18] = 23, [19] = 23, [21] = 23, [31] = 23, [42] = 46, [48] = 6, [49] = 52,
        [101] = -101, [104] = 103, [106] = 105, [107] = -111, [108] = 116, [109] = -111, [110] = -110, [111] = 112,
        [114] = -114, [115] = -115, [117] = 112
    };

    private static Texture2D hats;

    internal static Texture2D Hats => hats != null ? hats : hats = Resources.Load<NpcCatalog>("NpcCatalog")?.hatsAtlas;

    /// <summary>Hat.which of "hat_N", or -1.</summary>
    internal static int HatIndex(string hatId) => hatId != null && hatId.StartsWith("hat_", StringComparison.Ordinal) &&
        int.TryParse(hatId.Substring(4), out int which) ? which : -1;

    /// <summary>Hat.isMask: named "Mask" and not hiding the hair; facing away its strap is over the hair and its top behind the head.</summary>
    internal static bool IsMask(int hat) => hat is 8 or 9 or 10 or 44 or 56 or 67;
    /// <summary>Hat.isPrismatic: the Magic Cowboy Hat and the Magic Turban.</summary>
    internal static bool IsPrismatic(int hat) => hat is 73 or 74;

    /// <summary>How far down the hat sits for a hair style, in source pixels.</summary>
    internal static float HatDrop(int hat, int style) => MovedByHair.Contains(hat) ? HatOffset[(style % 16 + 16) % 16] / 4f : 0f;

    /// <summary>
    /// FarmerRenderer.drawHairAndAccesories: the hair seen under a hat (-1 none), its sheet and source facing
    /// 0 up, 1 right, 2 down, 3 left. False when the hat hides it. <paramref name="mirrored"/>: the right side turned over.
    /// </summary>
    internal static bool HairOf(FarmerSpriteCatalog catalog, int style, int hat, int facing, out Texture2D sheet, out Rect source, out bool mirrored)
    {
        sheet = null;
        source = default;
        mirrored = false;
        if (NoHair.Contains(hat)) return false;
        int shown = hat < 0 || FullHair.Contains(hat) ? style : UnderHat(style);
        sheet = HairSheet(catalog, shown, out source);
        // Every style of hairstyles2 has a left side of its own (usesUniqueLeftSprite).
        bool ownLeft = facing == 3 && (shown < 0 || catalog.HairUsesUniqueLeft(shown));
        mirrored = facing == 3 && !ownLeft;
        source.y += ownLeft ? 96f : facing == 0 ? 64f : facing == 2 ? 0f : 32f;
        return true;
    }

    private static int UnderHat(int style) => KeptUnderHat.Contains(style) ? style :
        Covered.TryGetValue(style, out int covered) ? covered : style >= 100 ? style : style < 16 ? 7 : 30;

    /// <summary>The front of a hair style: hairstyles.png, or a tile of hairstyles2.png for the styles from 100.</summary>
    private static Texture2D HairSheet(FarmerSpriteCatalog catalog, int style, out Rect source)
    {
        if (style >= 0 && style < 100)
        {
            source = new Rect(style % 8 * 16, style / 8 * 96, 16, 32);
            return catalog.hairstyles;
        }
        Vector2Int tile = style switch
        {
            -101 => new Vector2Int(2, 16),
            -110 => new Vector2Int(5, 16),
            -111 => new Vector2Int(6, 16),
            -114 => new Vector2Int(3, 16),
            -115 => new Vector2Int(4, 16),
            _ => new Vector2Int((style - 100) % 8, (style - 100) / 8 * 8)
        };
        source = new Rect(tile.x * 16, tile.y * 16, 16, 32);
        return catalog.hairstyles2;
    }

    /// <summary>FarmerRenderer.draw at a place, facing down. <paramref name="frame"/> is a walking frame, 0 to 2.</summary>
    internal static void Draw(PlayerAppearance farmer, string hatId, Vector2 at, int frame = 0, bool night = false, float pixel = 4f)
    {
        FarmerSpriteCatalog catalog = FarmerSpriteCatalog.Load();
        FarmerLook look = farmer != null ? farmer.Look : null;
        if (look == null || catalog == null || Event.current.type != EventType.Repaint) return;
        DrawLayers(look, catalog, HatIndex(hatId), at, frame, 2, null, pixel);
        if (night) DrawLayers(look, catalog, HatIndex(hatId), at, frame, 2, Night, pixel);
    }

    /// <summary>A farmer standing still, facing 0 up, 1 right, 2 down or 3 left.</summary>
    internal static void Draw(FarmerLook look, Vector2 at, int facing = 2, string hatId = null)
    {
        FarmerSpriteCatalog catalog = FarmerSpriteCatalog.Load();
        if (look != null && catalog != null && Event.current.type == EventType.Repaint)
            DrawLayers(look, catalog, HatIndex(hatId), at, 0, facing, null, 4f);
    }

    /// <summary>FarmerRenderer.draw with any frame of the sheet, seen from 0 up, 1 right, 2 down or 3 left.</summary>
    internal static void DrawFrame(PlayerAppearance farmer, string hatId, Vector2 at, int sheetFrame, int facing)
    {
        FarmerSpriteCatalog catalog = FarmerSpriteCatalog.Load();
        FarmerLook look = farmer != null ? farmer.Look : null;
        if (look != null && catalog != null && Event.current.type == EventType.Repaint)
            DrawLayers(look, catalog, HatIndex(hatId), at, sheetFrame % 6, facing, null, 4f, sheetFrame);
    }

    private static void DrawLayers(FarmerLook look, FarmerSpriteCatalog catalog, int hat, Vector2 at, int frame, int facing, Color? shade,
        float pixel, int sheetFrame = -1)
    {
        Texture2D body = look.Body != null ? look.Body : look.Female ? catalog.femaleBase : catalog.maleBase;
        // Standing still is frame 0 facing down, 6 to the side (turned over for the left) and 12 facing away.
        int down = FarmerFrames.FeatureY((facing == 0 ? 12 : facing == 2 ? 0 : 6) + frame), height = look.Female ? 1 : 0, style = look.Hair, row = facing == 0 ? 64 : facing == 2 ? 0 : 32;
        if (sheetFrame >= 0) (down, row) = (FarmerFrames.FeatureY(sheetFrame), sheetFrame / 6 * 32);
        bool left = facing == 3;
        void Layer(Texture2D sheet, float x, float y, Rect source, Color tint, bool flip = false)
        {
            if (sheet == null || source.xMax > sheet.width || source.yMax > sheet.height) return;
            if (flip) source = new Rect(source.xMax, source.y, -source.width, source.height);
            StardewUiAtlas.DrawSheet(sheet, new Rect(at.x + x * pixel, at.y + y * pixel, Mathf.Abs(source.width) * pixel, source.height * pixel), source, tint);
        }
        void Arms() => Layer(body, 0f, 0f, new Rect(96 + frame * 16, row, 16, 32), shade ?? look.SkinColor, left);

        if (facing == 0) Arms();
        Layer(body, 0f, 0f, new Rect(frame * 16, row, 16, 32), shade ?? look.SkinColor, left);
        int pants = Mathf.Clamp(look.Pants, 0, 19), shirt = Mathf.Clamp(look.Shirt, 0, 303);
        Layer(catalog.pants, 0f, 0f, new Rect(pants % 10 * 192 + (look.Female ? 96 : 0) + frame * 16, pants / 10 * 688 + row, 16, 32), shade ?? look.PantsColor, left);
        var shirtSource = new Rect(shirt % 16 * 8, shirt / 16 * 32 + facing switch { 0 => 24, 1 => 8, 3 => 16, _ => 0 }, 8, 8);
        Layer(catalog.shirts, 4f, 14 + down + height, shirtSource, shade ?? Color.white);
        shirtSource.x += 128f;
        Layer(catalog.shirts, 4f, 14 + down + height, shirtSource, shade ?? Color.white);

        void Accessory()
        {
            if (look.Accessory < 0 || facing == 0) return;
            int accessory = Mathf.Clamp(look.Accessory, 0, 19);
            Layer(catalog.accessories, 0f, 1 + down + height, new Rect(accessory % 8 * 16, accessory / 8 * 32 + (facing == 2 ? 0 : 16), 16, 16),
                shade ?? (accessory < 6 ? look.HairColor : Color.white), left);
        }
        if (look.Accessory < 8) Accessory();
        if (HairOf(catalog, style, hat, facing, out Texture2D sheet, out Rect source, out bool mirrored))
            Layer(sheet, 0f, down + (facing == 0 ? 1 : 0) + FarmerSpriteCatalog.HairDrawShift(style, !look.Female), source,
                shade ?? look.HairColor, mirrored);
        if (look.Accessory >= 8) Accessory();
        if (hat >= 0 && Hats != null)
            Layer(Hats, -2f, down - 3 + height + HatDrop(hat, style),
                new Rect(hat * 20 % Hats.width, hat * 20 / Hats.width * 80 + facing switch { 0 => 60, 1 => 20, 3 => 40, _ => 0 }, 20, 20),
                IsPrismatic(hat) ? JunimoColors.Prismatic(0) : Color.white);
        if (facing != 0) Arms();
    }

    /// <summary>drawMiniPortrat: the head and the hair, 16x15 (a woman's head 16x16), without a hat.</summary>
    internal static void DrawMini(PlayerAppearance farmer, Vector2 at, float pixel)
    {
        FarmerSpriteCatalog catalog = FarmerSpriteCatalog.Load();
        FarmerLook look = farmer != null ? farmer.Look : null;
        if (look == null || catalog == null || Event.current.type != EventType.Repaint) return;
        Texture2D body = look.Body != null ? look.Body : look.Female ? catalog.femaleBase : catalog.maleBase;
        float head = look.Female ? 16f : 15f;
        StardewUiAtlas.DrawSheet(body, new Rect(at.x, at.y, 16f * pixel, head * pixel), new Rect(0, 0, 16, head), look.SkinColor);
        Texture2D hair = HairSheet(catalog, look.Hair, out Rect source);
        source.height = 15f;
        StardewUiAtlas.DrawSheet(hair, new Rect(at.x, at.y + (1 + FarmerSpriteCatalog.HairDrawShift(look.Hair, !look.Female)) * pixel,
            16f * pixel, 15f * pixel), source, look.HairColor);
    }
}
