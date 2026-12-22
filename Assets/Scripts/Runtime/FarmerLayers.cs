using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// FarmerRenderer.draw in the world: the farmer's base, pants, shirt, face, accessory, hair, hat and arms, one
/// SpriteRenderer each inside the farmer's sorting group. Every offset is in source pixels from the frame's
/// top-left corner (y down), which is Farmer.Position + (0, -96) at four screen pixels each; the farmer's
/// transform is the middle of the 16x32 frame.
/// </summary>
internal sealed class FarmerLayers
{
    // The order the layer depths of FarmerRenderer give, with room for what the farmer holds.
    internal const int SwipeBehind = 15, ToolBehind = 16, HatBehind = 18, ArmsBehind = 20, Body = 21, SlingshotSide = 22,
        ToolFront = 34, SwipeFront = 35, ItemFront = 36;
    private const int Lids = 22, Eyes = 23, Pants = 24, Shirt = 25, Dye = 26, AccessoryUnder = 27, Hair = 28,
        AccessoryOver = 29, HatOver = 30, Arms = 31, PantsOver = 32;

    private const float Px = 1f / 16f;

    private readonly Transform farmer;
    private readonly SpriteRenderer body, pants, shirt, dye, lids, eyes, accessory, hair, hat, hatTop, arms;
    private readonly SpriteRenderer[] all;
    // The farmer's own recoloured sheet is cut here: its sprites go with it. Everything else is in AtlasSprites.
    private readonly Dictionary<RectInt, Sprite> bodyCuts = new();
    private Texture2D cutFrom;

    internal IReadOnlyList<SpriteRenderer> Parts => all;

    internal FarmerLayers(Transform farmer)
    {
        this.farmer = farmer;
        body = Part("Body", null);
        pants = Part("Pants", body);
        shirt = Part("Shirt", body);
        dye = Part("ShirtDye", body);
        lids = Part("Eyelids", body);
        eyes = Part("Eyes", body);
        accessory = Part("Accessory", body);
        hair = Part("Hair", body);
        hat = Part("Hat", body);
        hatTop = Part("HatTop", body);
        arms = Part("Arms", body);
        all = new[] { body, pants, shirt, dye, lids, eyes, accessory, hair, hat, hatTop, arms };
    }

    private SpriteRenderer Part(string name, SpriteRenderer like)
    {
        Transform found = farmer.Find(name);
        if (found != null && found.TryGetComponent(out SpriteRenderer existing))
        {
            existing.flipY = false;
            return existing;
        }
        var part = new GameObject(name).AddComponent<SpriteRenderer>();
        part.transform.SetParent(farmer, false);
        part.gameObject.layer = farmer.gameObject.layer;
        if (like != null)
        {
            part.sharedMaterial = like.sharedMaterial;
            part.sortingLayerID = like.sortingLayerID;
            part.maskInteraction = like.maskInteraction;
        }
        return part;
    }

    /// <summary>What one drawing of the farmer needs besides their look.</summary>
    internal struct Pose
    {
        internal FarmerFrame Frame;
        /// <summary>Farmer.FacingDirection: 0 up, 1 right, 2 down, 3 left (sideways the frame's flip decides).</summary>
        internal int Facing;
        /// <summary>Where the frame is drawn from its usual place, in world units: jitter, a jump, a horse.</summary>
        internal Vector2 Offset;
        /// <summary>Farmer.armOffset in screen pixels, y down.</summary>
        internal Vector2 ArmOffset;
        /// <summary>Farmer.currentEyes, 0 when the frame's own eyes show.</summary>
        internal int Eyes;
        internal int Hat;
        /// <summary>glowingColor and glowingTransparency: the farmer drawn once more in that colour.</summary>
        internal Color Glow;
        internal float GlowStrength;
        internal bool Hidden;
    }

    internal void Draw(FarmerLook look, FarmerSpriteCatalog catalog, in Pose pose)
    {
        if (look == null || catalog == null) return;
        Texture2D sheet = look.Body != null ? look.Body : look.Female ? catalog.femaleBase : catalog.maleBase;
        if (sheet != cutFrom)
        {
            Forget();
            cutFrom = sheet;
        }
        if (pose.Hidden)
        {
            foreach (SpriteRenderer part in all) part.enabled = false;
            return;
        }

        FarmerFrame frame = pose.Frame;
        int facing = pose.Facing is 1 or 3 ? frame.Flip ? 3 : 1 : pose.Facing;
        int column = frame.Index % 6 * 16, row = frame.Index / 6 * 32;
        // positionOffset, and featureXOffsetPerFrame (away from the way a flipped frame looks).
        var corner = new Vector2(frame.X, frame.Y);
        int down = FarmerFrames.FeatureY(frame.Index), side = FarmerFrames.FeatureX(frame.Index);
        int height = look.Female ? 1 : 0;
        Color glow = pose.Glow;
        float strength = pose.GlowStrength;
        Vector2 offset = pose.Offset;

        void Place(SpriteRenderer part, Sprite sprite, Vector2 at, Vector2 size, bool flip, int order, Color tint)
        {
            part.enabled = sprite != null;
            if (sprite == null) return;
            part.sprite = sprite;
            part.flipX = flip;
            part.sortingOrder = order;
            part.color = strength > 0f ? Color.Lerp(tint, new Color(glow.r, glow.g, glow.b, tint.a), strength) : tint;
            Vector2 middle = corner + at + size / 2f;
            part.transform.localPosition = new Vector3(offset.x - 0.5f + middle.x * Px, offset.y + 1f - middle.y * Px, 0f);
            part.transform.localRotation = Quaternion.identity;
        }
        void Sheet(SpriteRenderer part, Texture2D from, RectInt source, Vector2 at, bool flip, int order, Color tint) =>
            Place(part, AtlasSprites.FromTop(from, source, new Vector2(0.5f, 0.5f)), at, source.size, flip, order, tint);

        var whole = new Vector2(16f, 32f);
        Place(body, Cut(new RectInt(column, row, 16, 32)), Vector2.zero, whole, frame.Flip, Body, look.SkinColor);
        Place(arms, Cut(new RectInt(column + (frame.SecondaryArm ? 192 : 96), row, 16, 32)), pose.ArmOffset / 4f, whole, frame.Flip,
            facing == 0 ? ArmsBehind : Arms, look.SkinColor);

        int style = Mathf.Clamp(look.Pants, 0, 19);
        // Asleep on the ground (frame 5) the pants cover everything.
        Sheet(pants, catalog.pants, new RectInt(style % 10 * 192 + (look.Female ? 96 : 0) + column, style / 10 * 688 + row, 16, 32),
            Vector2.zero, frame.Flip, frame.Index == 5 ? PantsOver : Pants, look.PantsColor);

        style = Mathf.Clamp(look.Shirt, 0, 303);
        int across = facing == 3 ? -side : side;
        var front = new RectInt(style % 16 * 8, style / 16 * 32 + facing switch { 0 => 24, 1 => 8, 3 => 16, _ => 0 }, 8, 8);
        var chest = new Vector2(4 + across, 14 + down + height);
        Sheet(shirt, catalog.shirts, front, chest, false, Shirt, Color.white);
        Sheet(dye, catalog.shirts, new RectInt(front.x + 128, front.y, 8, 8), chest, false, Dye, Color.white);

        bool blink = pose.Eyes > 0 && facing != 0;
        lids.enabled = eyes.enabled = blink;
        if (blink)
        {
            int wide = facing == 2 ? 6 : 2, x = 5 + (frame.Flip ? -side : side) + (facing == 1 ? 3 : facing == 3 ? 1 : 0);
            Place(lids, Cut(new RectInt(5, 16, wide, 2)), new Vector2(x, down + (look.Female || facing == 2 ? 10 : 9)),
                new Vector2(wide, 2f), false, Lids, look.SkinColor);
            Place(eyes, Cut(new RectInt(264 + (facing == 3 ? 4 : 0), 2 + (pose.Eyes - 1) * 2, wide, 2)),
                new Vector2(x, down + (facing == 2 ? 11 : 10)), new Vector2(wide, 2f), false, Eyes, look.SkinColor);
        }

        accessory.enabled = look.Accessory >= 0 && facing != 0;
        if (accessory.enabled)
        {
            int which = Mathf.Clamp(look.Accessory, 0, 19);
            Sheet(accessory, catalog.accessories, new RectInt(which % 8 * 16, which / 8 * 32 + (facing == 2 ? 0 : 16), 16, 16),
                new Vector2(across, 1 + down + (look.Female ? 1 : 0)), facing == 3, which < 8 ? AccessoryUnder : AccessoryOver,
                which < 6 ? look.HairColor : Color.white);
        }

        hair.enabled = FarmerPortrait.HairOf(catalog, look.Hair, pose.Hat, facing, out Texture2D hairSheet, out Rect cut, out bool mirrored);
        if (hair.enabled)
            Sheet(hair, hairSheet, new RectInt((int)cut.x, (int)cut.y, 16, 32),
                new Vector2(across, down + (facing == 0 ? 1 : 0) + FarmerSpriteCatalog.HairDrawShift(look.Hair, !look.Female)),
                mirrored, Hair, look.HairColor);

        Texture2D hats = pose.Hat >= 0 ? FarmerPortrait.Hats : null;
        hat.enabled = hatTop.enabled = hats != null;
        if (hats == null) return;
        var on = new Vector2((frame.Flip ? -side : side) - 2, down - 3 + height + FarmerPortrait.HatDrop(pose.Hat, look.Hair));
        var worn = new RectInt(pose.Hat * 20 % hats.width, pose.Hat * 20 / hats.width * 80 + facing switch { 0 => 60, 1 => 20, 3 => 40, _ => 0 }, 20, 20);
        Color shine = FarmerPortrait.IsPrismatic(pose.Hat) ? JunimoColors.Prismatic(0) : Color.white;
        bool mask = facing == 0 && FarmerPortrait.IsMask(pose.Hat);
        hatTop.enabled = mask;
        if (mask)
        {
            Sheet(hat, hats, new RectInt(worn.x, worn.y + 11, 20, 9), on + new Vector2(0f, 11f), false, HatOver, shine);
            Sheet(hatTop, hats, new RectInt(worn.x, worn.y, 20, 11), on, false, HatBehind, shine);
        }
        else Sheet(hat, hats, worn, on, false, HatOver, shine);
    }

    private Sprite Cut(RectInt source)
    {
        if (bodyCuts.TryGetValue(source, out Sprite sprite) && sprite != null) return sprite;
        return bodyCuts[source] = FarmerSpriteCatalog.Slice(cutFrom, source.x, source.y, source.width, source.height);
    }

    /// <summary>Drops the frames cut from a body that is about to be replaced.</summary>
    internal void Forget()
    {
        foreach (Sprite sprite in bodyCuts.Values) if (sprite != null) Object.Destroy(sprite);
        bodyCuts.Clear();
        cutFrom = null;
    }
}
