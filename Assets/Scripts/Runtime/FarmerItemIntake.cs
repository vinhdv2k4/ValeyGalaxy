using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Farmer.showItemIntake: what is picked up rises out of the farmer's hands, a picture for each frame of the
/// animations 279 to 282, the last one shrinking and fading over the head.
/// </summary>
internal static class FarmerItemIntake
{
    // From Farmer.Position, in pixels, by FacingDirection (0 up, 1 right, 2 down, 3 left).
    private static readonly Vector2[][] Places =
    {
        new Vector2[] { new(0f, -32f), new(0f, -43f), new(0f, -128f), new(0f, -120f), new(0f, -120f) },
        new Vector2[] { new(28f, -64f), new(24f, -72f), new(4f, -128f), new(0f, -124f), new(0f, -124f) },
        new Vector2[] { new(0f, -32f), new(0f, -43f), new(0f, -128f), new(0f, -120f), new(0f, -120f) },
        new Vector2[] { new(-32f, -64f), new(-28f, -76f), new(-16f, -128f), new(0f, -124f), new(0f, -124f) }
    };
    private static readonly float[] Lengths = { 100f, 100f, 100f, 200f, 200f };

    /// <summary><paramref name="carried"/>: the same item is in hand, so the last picture is the one already carried.</summary>
    internal static void Play(CharacterMotor motor, Sprite icon, bool carried)
    {
        GameLocation map = LocationManager.Instance?.CurrentLocation;
        if (map == null || motor == null || icon == null) return;
        int facing = HorseRider.Direction(motor.Facing);
        FarmerFrame[] frames = FarmerFrames.Of(FarmerAnimationAction.Harvest, facing);
        Vector2 position = WorldSprite.FarmerPosition(map, motor);
        int order = motor.TryGetComponent(out SortingGroup group) ? group.sortingOrder : WorldSortOrder.GetOrder(motor.StandingPosition.y);
        Rect cell = icon.textureRect;
        var source = new RectInt((int)cell.x, (int)(icon.texture.height - cell.yMax), (int)cell.width, (int)cell.height);
        for (int i = 0; i < Lengths.Length; i++)
        {
            bool last = i == Lengths.Length - 1;
            if (last && carried) return;
            WorldSprite picture = WorldSprite.Add(map, icon.texture, source, position + Places[facing][i]);
            picture.DelayMs = FarmerFrames.StartOf(frames, i + 1) * 1000f;
            picture.FrameMs = Lengths[i];
            picture.SortingOrder = order + (facing == 0 ? -1 : 1);
            if (!last) continue;
            picture.AlphaFade = 0.02f;
            picture.ScaleChange = -0.02f;
        }
    }
}
