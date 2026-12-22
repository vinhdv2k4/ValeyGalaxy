using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Farmer.eatObject's animation, shared by the local farmer and the other farmers' puppets so
/// everyone sees the same thing.
/// Eating is FarmerSprite animation 216 with Farmer.showEatingItem on its frames:
/// the food is held over the head on frame 84, tossed up with a "dwop" on frame 85, the farmer
/// hops to catch it on frame 86, and when the bite ends the crunch plays and crumbs fly.
/// Drinking is animation 294 (the jug drawn in the arms) with Farmer.drinkGlug:
/// a gulp and a falling drop each time frame 93 begins.
/// The Stardrop is held up for a second, turning, and the farmer glows once it is eaten.
/// </summary>
internal static class FarmerEatingSequence
{
    private const float TicksPerSecond = 60f;

    // showEatingItem draws the food from Farmer.Position, and the standing point (the collider
    // centre) is Position + (32, 16): a 64px sprite with its top-left at Position + o is centred
    // at the standing point + o + (0, 16) (in pixels, y down).
    private static readonly Vector2 HoldOffset = new(-21f / 64f, 96f / 64f);
    private static readonly Vector2 TossOffset = new(-21f / 64f, 92f / 64f);
    // Tossed: motion (0.8, -11) px per tick, acceleration (0, 0.5), rotationChange -0.01, 650ms.
    private const float TossSeconds = 0.65f;
    // Crumbs: a 16px square at Position + (24, -48), its centre 56px above the standing point.
    private static readonly Vector2 CrumbOffset = new(0f, 56f / 64f);
    // drinkGlug's drop: 5px at Position + (32 ± 8, -48), its centre 61.5px above the standing point.
    private static readonly Vector2 DropOffset = new(2.5f / 64f, 61.5f / 64f);

    private const string StardropId = "object_434";
    // Farmer.doneEating: Color(200, 0, 255).
    private static readonly Color StardropGlow = new(200f / 255f, 0f, 1f);

    private static FarmerFrame[] EatFrames(bool stardrop)
    {
        FarmerFrame[] frames = FarmerFrames.Of(FarmerAnimationAction.Eat, 2);
        return stardrop ? FarmerFrames.With(frames, 1, 1000) : frames;
    }

    /// <summary>Total length of the eating or drinking sequence.</summary>
    internal static float Length(bool drink) =>
        FarmerFrames.Seconds(drink ? FarmerFrames.Of(FarmerAnimationAction.Drink, 2) : EatFrames(false));

    internal static IEnumerator Play(PlayerAnimationController animation, PlayerAppearance appearance,
        CharacterMotor motor, Sprite icon, bool drink, string itemId)
    {
        if (motor != null)
        {
            motor.SetMovement(Vector2.zero);
            motor.FaceTowards(Vector2.down);
        }

        if (drink) yield return PlayDrink(animation, appearance, motor, itemId);
        else yield return PlayEat(animation, appearance, motor, icon, itemId == StardropId);

        appearance?.ClearDisplayedItem();
        animation?.StopAction();
    }

    private static IEnumerator PlayEat(PlayerAnimationController animation, PlayerAppearance appearance,
        CharacterMotor motor, Sprite icon, bool stardrop)
    {
        FarmerFrame[] frames = EatFrames(stardrop);
        animation?.Play(FarmerAnimationAction.Eat, frames, broadcast: false);
        float holdAt = FarmerFrames.StartOf(frames, 1), tossAt = FarmerFrames.StartOf(frames, 2);
        float hopAt = FarmerFrames.StartOf(frames, 4), biteAt = FarmerFrames.StartOf(frames, 5);
        float start = Time.time;
        float Elapsed() => Time.time - start;
        // The Stardrop turns: eight pictures, twice round while it is held and once while it flies.
        Sprite Picture(float since, float frameSeconds) => !stardrop ? icon :
            AtlasSprites.FromTop(StardewUiAtlas.Cursors, 368 + 16 * ((int)(since / frameSeconds) % 8), 16, 16, 16, new Vector2(0.5f, 0.5f));

        // Frame 84: held still over the head.
        while (Elapsed() < holdAt) yield return null;
        while (Elapsed() < tossAt)
        {
            appearance?.ShowHeldAt(Picture(Elapsed() - holdAt, 0.06275f), HoldOffset, 0.1f);
            yield return null;
        }

        // Frame 85: tossed up, falling back into the mouth.
        if (!stardrop) GameAudio.Play("dwop");
        float tossEnd = tossAt + TossSeconds;
        bool hopped = false;
        while (Elapsed() < tossEnd)
        {
            float n = (Elapsed() - tossAt) * TicksPerSecond;
            Vector2 travelled = new(0.8f * n, 11f * n - 0.25f * n * (n - 1f));
            appearance?.ShowHeldAt(Picture(Elapsed() - tossAt, 0.08125f), TossOffset + travelled / 64f, 0.1f, 0.01f * n * Mathf.Rad2Deg);
            if (!hopped && Elapsed() >= hopAt) hopped = Hop(appearance);
            yield return null;
        }
        appearance?.ClearDisplayedItem();

        // Frame 86: the farmer hops to catch it.
        while (Elapsed() < hopAt) yield return null;
        if (!hopped) Hop(appearance);

        // The end of frame 86: the bite, and eight crumbs of the food.
        while (Elapsed() < biteAt) yield return null;
        GameAudio.Play("eat");
        SpawnCrumbs(appearance, motor, icon);
        while (Elapsed() < FarmerFrames.Seconds(frames)) yield return null;
    }

    private static IEnumerator PlayDrink(PlayerAnimationController animation, PlayerAppearance appearance,
        CharacterMotor motor, string itemId)
    {
        FarmerFrame[] frames = FarmerFrames.Of(FarmerAnimationAction.Drink, 2);
        animation?.Play(FarmerAnimationAction.Drink, broadcast: false);
        float start = Time.time;
        Color color = DrinkColor(itemId);
        for (int i = 0; i < frames.Length; i++)
        {
            if (frames[i].Index != 93) continue;
            while (Time.time - start < FarmerFrames.StartOf(frames, i)) yield return null;
            GameAudio.Play("gulp");
            SpawnDrop(appearance, motor, color);
        }
        while (Time.time - start < FarmerFrames.Seconds(frames)) yield return null;
    }

    /// <summary>
    /// Farmer.doneEating for the Stardrop: the music stops, the farmer holds frame 57 for 6 s glowing and
    /// shaking while it rises over them and sprinkles draw near, then the caller's words. The farmer stands still 8 s.
    /// </summary>
    internal static IEnumerator Stardrop(PlayerAnimationController animation, PlayerAppearance appearance,
        CharacterMotor motor, NetworkCharacterStats stats, System.Action words)
    {
        GameAudio.PlayMusic("none");
        GameAudio.Play("stardrop");
        animation?.HoldReward();
        if (animation != null) animation.JitterStrength = 1f;
        EnergyBarHud.StardropEaten(stats);
        GameLocation map = LocationManager.Instance?.CurrentLocation;
        if (motor != null) motor.StartCoroutine(WizardMagic.ScreenGlow(StardropGlow, 6f));
        if (map != null && motor != null)
        {
            Vector2 position = WorldSprite.FarmerPosition(map, motor);
            WorldSprite drop = WorldSprite.Add(map, StardewUiAtlas.Cursors, new RectInt(368, 16, 16, 16), position + new Vector2(-8f, -128f));
            if (drop != null)
            {
                drop.FrameMs = 60f;
                drop.Frames = 8;
                drop.Loops = 40;
                drop.Alpha = 0.75f;
                drop.AlphaFade = 1f / 400f;
                drop.Motion = new Vector2(0f, -0.25f);
                drop.ScaleChange = 0.0075f;
            }
            int x = Mathf.FloorToInt((position.x + 32f) / 64f), y = Mathf.FloorToInt((position.y + 16f) / 64f);
            WorldSprite.Sprinkle(map, x, y, 9, 9, 6000, 100, StardropGlow, towardCenter: true);
            WorldSprite.Sprinkle(map, x, y, 9, 9, 6000, 300, Color.cyan, towardCenter: true);
        }
        // Farmer.startGlowing(color, false, 0.1): up and down by 0.1 a tick.
        for (float t = 0f; t < 6f; t += Time.deltaTime)
        {
            appearance?.Flash(StardropGlow, Mathf.PingPong(t * TicksPerSecond * 0.1f, 1f));
            yield return null;
        }
        appearance?.Flash(default, 0f);
        animation?.StopAction();
        words?.Invoke();
        yield return new WaitForSeconds(2f);
    }

    private static bool Hop(PlayerAppearance appearance)
    {
        // showEatingItem, frame 86: yJumpVelocity 6, yJumpOffset 1.
        if (appearance != null) FarmerHop.Begin(appearance.gameObject, 6f);
        return true;
    }

    private static void SpawnCrumbs(PlayerAppearance appearance, CharacterMotor motor, Sprite icon)
    {
        if (appearance == null || icon == null) return;
        // The 4x4 pixels at (8, 8) of the 16x16 icon, drawn at the icon's scale.
        Rect r = icon.rect;
        var crumb = Sprite.Create(icon.texture,
            new Rect(r.x + r.width * 0.5f, r.y + r.height * 0.25f, r.width * 0.25f, r.height * 0.25f),
            new Vector2(0.5f, 0.5f), r.width);
        Object.Destroy(crumb, 1f);
        Vector3 origin = StandingPoint(appearance, motor) + (Vector3)CrumbOffset;
        Sorting(appearance, out int layer, out int order);
        for (int i = 0; i < 8; i++)
        {
            var motion = new Vector2(Random.Range(-30, 31) / 10f, Random.Range(-6, -3));
            FarmerEatingBit.Spawn(crumb, Color.white, origin, motion, 0.5f, 0f, 0.4f, layer, order);
        }
    }

    private static void SpawnDrop(PlayerAppearance appearance, CharacterMotor motor, Color color)
    {
        if (appearance == null) return;
        Vector3 origin = StandingPoint(appearance, motor) + (Vector3)DropOffset + Vector3.right * (Random.Range(-2, 3) * 4f / 64f);
        Sorting(appearance, out int layer, out int order);
        FarmerEatingBit.Spawn(FarmerEatingBit.Pixel(), color, origin, Vector2.zero, 0.5f, 0.04f, 10f, layer, order);
    }

    private static Vector3 StandingPoint(PlayerAppearance appearance, CharacterMotor motor) =>
        motor != null ? motor.StandingPosition : appearance.transform.position + Vector3.down * 0.75f;

    /// <summary>Just in front of the farmer, like the original's standingY / 10000 + 0.01.</summary>
    private static void Sorting(PlayerAppearance appearance, out int layer, out int order)
    {
        var group = appearance.GetComponent<SortingGroup>();
        layer = group != null ? group.sortingLayerID : 0;
        order = (group != null ? group.sortingOrder : WorldSortOrder.GetOrder(StandingPoint(appearance, null).y)) + 1;
    }

    /// <summary>drinkGlug's colors, by the drink's object index.</summary>
    private static Color DrinkColor(string itemId)
    {
        int index = -1;
        if (!string.IsNullOrEmpty(itemId) && itemId.StartsWith("object_"))
        {
            int end = itemId.IndexOf('@');
            int.TryParse(end < 0 ? itemId.Substring(7) : itemId.Substring(7, end - 7), out index);
        }
        return index switch
        {
            346 => new Color(1f, 165f / 255f, 0f),                 // Beer: Orange
            395 or 167 or 253 => (Color)new Color32(46, 20, 0, 255),      // Coffee, Joja Cola, Espresso
            350 or 614 => new Color(144f / 255f, 238f / 255f, 144f / 255f), // Juice, Green Tea: LightGreen
            184 or 186 or 436 or 438 => Color.white,               // Milk
            351 => new Color(50f / 255f, 205f / 255f, 50f / 255f), // Muscle Remedy: LimeGreen
            349 => Color.red,                                      // Energy Tonic
            348 => new Color(128f / 255f, 0f, 128f / 255f),        // Wine: Purple
            _ => new Color(173f / 255f, 216f / 255f, 230f / 255f)  // LightBlue
        };
    }
}
