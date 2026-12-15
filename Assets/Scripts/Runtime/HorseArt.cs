using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Animals/horse: 32x32 frames, seven to a row (0 down, 1-6 walking down; 7 right, 8-13 walking
/// right; 14 up, 15-20 walking up; 21-25 standing to the side; left is right flipped), the head drawn
/// over a rider facing down (160, 96, 9, 15), and Horse.draw's hat placement.
/// </summary>
internal static class HorseArt
{
    /// <summary>A world unit is a tile: 64 game pixels, 16 sprite pixels.</summary>
    internal const float Px = 1f / 64f;

    private static Texture2D sheet;
    private static Texture2D hats;
    private static readonly Dictionary<int, Sprite> frames = new();

    internal static Texture2D Sheet => sheet != null ? sheet : sheet = FarmRanchAssets.AnimalArt("horse");

    /// <summary>A frame with its pivot on pixel (16, 24), the point NPC.draw puts at Position + (64, 16) + drawOffset.</summary>
    internal static Sprite Frame(int index)
    {
        if (frames.TryGetValue(index, out Sprite sprite) && sprite != null) return sprite;
        Texture2D art = Sheet;
        if (art == null) return null;
        sprite = AtlasSprites.FromTop(art, index % 7 * 32, index / 7 * 32, 32, 32, new Vector2(0.5f, 8f / 32f), 16f, false);
        frames[index] = sprite;
        return sprite;
    }

    /// <summary>Horse.draw facing down with a rider: the head (160, 96, 9, 15) drawn over the farmer.</summary>
    internal static Sprite Head() => Sheet == null ? null :
        AtlasSprites.FromTop(Sheet, 160, 96, 9, 15, new Vector2(0f, 1f), 16f, false);

    /// <summary>Horse.draw: the sprite's pivot pixel relative to the standing point (the bounding box centre).</summary>
    internal static Vector3 BodyOffset(bool flip) => new((flip ? 8f : -8f) * Px, 16f * Px, 0f);

    /// <summary>Hat.draw: the hat's 20x20 cell for a direction (rows down, right, left, up per hat).</summary>
    internal static Sprite Hat(string itemId, int direction)
    {
        if (string.IsNullOrEmpty(itemId) || !itemId.StartsWith("hat_") || !int.TryParse(itemId.Substring(4), out int which))
            return null;
        if (hats == null) hats = Resources.Load<NpcCatalog>("NpcCatalog")?.hatsAtlas;
        if (hats == null) return null;
        int row = direction switch { 0 => 3, 2 => 0, 3 => 2, _ => 1 };
        int x = which * 20 % hats.width, top = which * 20 / hats.width * 80 + row * 20;
        if (top + 20 > hats.height) return null;
        return AtlasSprites.FromTop(hats, x, top, 20, 20, new Vector2(0f, 1f), 16f, false);
    }

    internal static int IdleFrame(int facing) => facing switch { 0 => 14, 2 => 0, _ => 7 };

    /// <summary>
    /// Horse.draw: where the hat goes for the horse's current frame, as the hat's top-left corner
    /// relative to the standing point (Unity units), the hat's direction, and whether it is drawn.
    /// </summary>
    internal static bool HatPlacement(int frame, bool flip, int facing, string hatId, float riderYOffset,
        out Vector3 topLeft, out int direction)
    {
        topLeft = default;
        direction = 2;
        if (string.IsNullOrEmpty(hatId) || !int.TryParse(hatId.Substring(4), out int which)) return false;
        Vector2 zero = Vector2.zero;
        bool side = facing is 1 or 3;
        switch (which)
        {
            case 6: zero.y += 2f; if (facing == 2) zero.y -= 1f; break;
            case 9: case 32: if (facing is 0 or 2) zero.y += 1f; break;
            case 10: zero.y += 3f; if (facing == 0) return false; break;
            case 11: case 39: if (side) zero.x += flip ? 2f : -2f; break;
            case 14: if (facing == 0) return false; break;
            case 26: if (side) zero.x += flip ? 1f : -1f; break;
            case 31: zero.y += 1f; break;
            case 56: case 67: if (facing == 0) return false; break;
        }
        zero *= 4f;
        Vector2 at;
        switch (frame)
        {
            case <= 6: at = new Vector2(30f, -42f - riderYOffset); direction = 2; break;
            case 7: case 11: at = new Vector2(flip ? -14f : 66f, -74f); break;
            case 8: at = new Vector2(flip ? -18f : 70f, -74f); break;
            case 9: at = new Vector2(flip ? -18f : 70f, -70f); break;
            case 10: at = new Vector2(flip ? -14f : 66f, -70f); break;
            case 12: at = new Vector2(flip ? -14f : 66f, -78f); break;
            case 13: at = new Vector2(flip ? -18f : 70f, -78f); break;
            case 21: at = new Vector2(flip ? -14f : 66f, -66f); break;
            case 22: at = new Vector2(flip ? -18f : 70f, -54f); break;
            case 23: case 24: at = new Vector2(flip ? -18f : 70f, -42f); break;
            default: at = new Vector2(28f, -106f - riderYOffset); direction = 0; break; // 14-20, 25
        }
        if (frame is (>= 7 and <= 13) or (>= 21 and <= 24)) direction = flip ? 3 : 1;
        // Hat.draw: drawn at location + (10, 10) with origin (3, 3) at scale 4, i.e. 2 px up-left of
        // location; location is Position + offset, and the standing point is Position + (56, 32).
        at += zero;
        topLeft = new Vector3((at.x - 58f) * Px, -(at.y - 34f) * Px, 0f);
        return true;
    }
}

/// <summary>Horse's AnimatedSprite: the frame shown, ridden walking loops and the idle fidgets.</summary>
internal sealed class HorseAnimator
{
    private readonly List<(int Frame, float Seconds, bool Flip)> frames = new();
    private int index;
    private float timer;
    private bool loop;

    internal int Facing { get; private set; } = 3;
    internal int Frame { get; private set; } = 7;
    internal bool Flip { get; private set; } = true;
    internal bool Playing => frames.Count > 0;
    /// <summary>Sprite.currentAnimationIndex of the walking loop (Farmer.showRiding's bounce), -1 when still.</summary>
    internal int WalkIndex => loop && frames.Count > 0 ? index : -1;

    /// <summary>Character.faceDirection: stops any animation on the standing frame of that side.</summary>
    internal void Face(int facing)
    {
        Facing = facing;
        frames.Clear();
        loop = false;
        Frame = HorseArt.IdleFrame(facing);
        Flip = facing == 3;
    }

    /// <summary>Horse.update with a moving rider: six 70 ms frames, hooves on the second to fourth.</summary>
    internal void Walk(int facing)
    {
        if (loop && frames.Count > 0 && Facing == facing) return;
        Facing = facing;
        frames.Clear();
        int first = facing switch { 0 => 15, 2 => 1, _ => 8 };
        bool flip = facing == 3;
        for (int i = 0; i < 6; i++) frames.Add((first + i, 0.07f, flip));
        loop = true;
        Start();
    }

    /// <summary>Horse.update without a rider: 0.2% a tick, a horse not facing down fidgets.</summary>
    internal void MaybeFidget(float deltaTime)
    {
        if (frames.Count > 0 || Facing == 2) return;
        if (Random.value >= 1f - Mathf.Pow(1f - 0.002f, deltaTime * 60f)) return;
        loop = false;
        int Ms(int min, int max) => Random.Range(min, max);
        switch (Facing)
        {
            case 0:
                frames.Add((25, Ms(250, 750) / 1000f, false));
                frames.Add((14, 0.01f, false));
                break;
            case 1:
            case 3:
                bool flip = Facing == 3;
                // Facing left the first 23 lasts 100 ms, facing right 400 ms.
                frames.Add((21, 0.1f, flip));
                frames.Add((22, 0.1f, flip));
                frames.Add((23, Facing == 3 ? 0.1f : 0.4f, flip));
                frames.Add((24, 0.4f, flip));
                frames.Add((23, 0.4f, flip));
                frames.Add((24, 0.4f, flip));
                frames.Add((23, 0.4f, flip));
                frames.Add((24, 0.4f, flip));
                frames.Add((23, 0.4f, flip));
                frames.Add((22, 0.1f, flip));
                frames.Add((21, 0.1f, flip));
                break;
        }
        Start();
    }

    private void Start()
    {
        index = 0;
        timer = 0f;
        Frame = frames[0].Frame;
        Flip = frames[0].Flip;
    }

    /// <summary>Advances the animation; true when a hoof landed (Horse.OnMountFootstep).</summary>
    internal bool Tick(float deltaTime)
    {
        if (frames.Count == 0) return false;
        bool step = false;
        timer += deltaTime;
        while (frames.Count > 0 && timer >= frames[index].Seconds)
        {
            timer -= frames[index].Seconds;
            index++;
            // The hoof is the second to fourth frame's start action (AnimationFrame frameStartBehavior).
            if (loop && index is 1 or 2 or 3) step = true;
            if (index >= frames.Count)
            {
                if (loop) index = 0;
                else
                {
                    Face(Facing);
                    return step;
                }
            }
        }
        if (frames.Count > 0)
        {
            Frame = frames[index].Frame;
            Flip = frames[index].Flip;
        }
        return step;
    }
}
