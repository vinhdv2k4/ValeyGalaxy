using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Farmer.eatObject's animation, shared by the local farmer and the other farmers' puppets so
/// everyone sees the same thing.
/// Eating is FarmerSprite animation 216 (the Eat clip) with Farmer.showEatingItem on its frames:
/// the food is held over the head on frame 84, tossed up with a "dwop" on frame 85, the farmer
/// hops to catch it on frame 86, and when the bite ends the crunch plays and crumbs fly.
/// Drinking is animation 294 (the Drink clip, the jug drawn in the arms) with Farmer.drinkGlug:
/// a gulp and a falling drop each time frame 93 ends.
/// </summary>
internal static class FarmerEatingSequence
{
    private const float TicksPerSecond = 60f;

    // Farmer_Eat keyframes: frame 84 (held up), 85 (toss), 86 (caught, 1ms then 400ms), 87 (chewing).
    private const float HoldAt = 0.017f;
    private const float TossAt = 0.267f;
    private const float HopAt = 0.667f;
    private const float BiteAt = 1.067f;
    private const float EatClipSeconds = 2.584f;

    // Farmer_Drink: the three ends of frame 93.
    private static readonly float[] GlugTimes = { 0.867f, 1.317f, 1.767f };
    private const float DrinkClipSeconds = 2.084f;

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

    /// <summary>Total length of the eating or drinking sequence.</summary>
    internal static float Length(bool drink) => drink ? DrinkClipSeconds : EatClipSeconds;

    internal static IEnumerator Play(PlayerAnimationController animation, PlayerAppearance appearance,
        CharacterMotor motor, Sprite icon, bool drink, string itemId)
    {
        if (motor != null)
        {
            motor.SetMovement(Vector2.zero);
            motor.FaceTowards(Vector2.down);
        }

        if (drink) yield return PlayDrink(animation, appearance, motor, itemId);
        else yield return PlayEat(animation, appearance, motor, icon);

        appearance?.ClearDisplayedItem();
        animation?.StopAction();
    }

    private static IEnumerator PlayEat(PlayerAnimationController animation, PlayerAppearance appearance,
        CharacterMotor motor, Sprite icon)
    {
        float clip = animation == null ? 0f : animation.Play(FarmerAnimationAction.Eat, broadcast: false);
        if (clip <= 0f) clip = EatClipSeconds;
        float start = Time.time;
        float Elapsed() => Time.time - start;

        // Frame 84: held still over the head.
        while (Elapsed() < HoldAt) yield return null;
        appearance?.ShowHeldAt(icon, HoldOffset, TossAt - HoldAt + 0.05f);
        while (Elapsed() < TossAt) yield return null;

        // Frame 85: tossed up, falling back into the mouth.
        GameAudio.Play("dwop");
        float tossEnd = TossAt + TossSeconds;
        bool hopped = false;
        while (Elapsed() < tossEnd)
        {
            float n = (Elapsed() - TossAt) * TicksPerSecond;
            Vector2 travelled = new(0.8f * n, 11f * n - 0.25f * n * (n - 1f));
            appearance?.ShowHeldAt(icon, TossOffset + travelled / 64f, 0.1f, 0.01f * n * Mathf.Rad2Deg);
            if (!hopped && Elapsed() >= HopAt) hopped = Hop(appearance);
            yield return null;
        }
        appearance?.ClearDisplayedItem();

        // Frame 86: the farmer hops to catch it.
        while (Elapsed() < HopAt) yield return null;
        if (!hopped) Hop(appearance);

        // The end of frame 86: the bite, and eight crumbs of the food.
        while (Elapsed() < BiteAt) yield return null;
        GameAudio.Play("eat");
        SpawnCrumbs(appearance, motor, icon);
        while (Elapsed() < clip) yield return null;
    }

    private static IEnumerator PlayDrink(PlayerAnimationController animation, PlayerAppearance appearance,
        CharacterMotor motor, string itemId)
    {
        float clip = animation == null ? 0f : animation.Play(FarmerAnimationAction.Drink, broadcast: false);
        if (clip <= 0f) clip = DrinkClipSeconds;
        float start = Time.time;
        Color color = DrinkColor(itemId);
        foreach (float glug in GlugTimes)
        {
            while (Time.time - start < glug) yield return null;
            GameAudio.Play("gulp");
            SpawnDrop(appearance, motor, color);
        }
        while (Time.time - start < clip) yield return null;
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
