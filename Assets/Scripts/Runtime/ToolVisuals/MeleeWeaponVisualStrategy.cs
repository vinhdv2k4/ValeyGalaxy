using UnityEngine;

/// <summary>
/// Six-frame sword/scythe pose (ordinary swipe).
/// Coordinates are offsets from playerPosition at 4x scale.
/// The weapon sprite's pivot (1, 1 from the bottom) is the same point as the
/// source origin (1, 15 from the top), so no pivot correction is needed.
/// </summary>
public class MeleeWeaponVisualStrategy : IToolVisualStrategy
{
    private readonly struct FramePose
    {
        public readonly float X;
        public readonly float Y;
        public readonly float Angle;

        public FramePose(float x, float y, float angle)
        {
            X = x;
            Y = y;
            Angle = angle;
        }
    }

    // Unity directions: Down, Right, Up, Left.
    private static readonly FramePose[][] Frames =
    {
        new[] { new FramePose(56, -16, 22.5f), new FramePose(52, -8, 90),
            new FramePose(40, 0, 90), new FramePose(16, 4, 135),
            new FramePose(8, 8, 180), new FramePose(12, 0, 202.5f) },
        new[] { new FramePose(40, -56, -45), new FramePose(56, -36, 0),
            new FramePose(60, -16, 45), new FramePose(60, -4, 90),
            new FramePose(36, 4, 112.5f), new FramePose(16, 4, 135) },
        new[] { new FramePose(32, -32, -135), new FramePose(32, -48, -90),
            new FramePose(48, -52, -67.5f), new FramePose(48, -52, -22.5f),
            new FramePose(56, -40, 0), new FramePose(64, -40, 22.5f) },
        new[] { new FramePose(-16, -80, 45), new FramePose(-48, -44, 0),
            new FramePose(-32, 16, -45), new FramePose(4, 44, -90),
            new FramePose(44, 52, -112.5f), new FramePose(80, 40, -135) }
    };

    // Daggers stab instead of swinging (MeleeWeapon.drawDuringUse, type 1): two frames, thrust then
    // drawn back, about the same (1, 15) origin and never flipped. Unity directions as above.
    private static readonly FramePose[][] DaggerFrames =
    {
        new[] { new FramePose(32, -12, 135), new FramePose(21, 0, 135) },
        new[] { new FramePose(48, -16, 45), new FramePose(56, -24, 45) },
        new[] { new FramePose(60, -40, -45), new FramePose(48, -48, -45) },
        new[] { new FramePose(16, -16, -135), new FramePose(8, -24, -135) }
    };

    // MeleeWeapon.drawDuringUse for a club's special (the smash), one pose per tool-swing frame:
    // x, y and radians as drawn there, about the sprite's top-left corner rather than the hilt.
    // Unity directions as above. Facing up the club is out of sight on the last frame.
    private const float Pi = Mathf.PI;
    private static readonly (float X, float Y, float Radians)[][] ClubSmashFrames =
    {
        new[] { (-24f, -93f, -Pi / 4f), (-16f, -81f, -Pi / 4f), (-16f, -65f, -Pi / 4f), (72f, 32f, -5f * Pi / 4f), (72f, 32f, -5f * Pi / 4f) },
        new[] { (-44f, -80f, -3f * Pi / 8f), (64f, -112f, Pi / 8f), (112f, -76f, 3f * Pi / 8f), (72f, -80f, Pi / 8f), (96f, -64f, Pi / 4f) },
        new[] { (-24f, -93f, -Pi / 4f), (-16f, -81f, -Pi / 4f), (-16f, -65f, -Pi / 4f), (-16f, -53f, -Pi / 4f), (0f, 0f, float.NaN) },
        new[] { (68f, -120f, Pi / 8f), (-32f, -32f, -1.963495f), (-12f, 8f, -2.748894f), (-36f, 8f, -3f * Pi / 4f), (-40f, 12f, 4.31969f) }
    };

    /// <summary>
    /// The club during its smash, by the tool swing's frame (ToolAnimationTimeline.ToolFrame).
    /// Facing down the farmer is drawn over it, otherwise it is in front.
    /// </summary>
    internal static ToolPose ClubSmashPose(int direction, float progress, InventorySlot slot)
    {
        direction = Mathf.Clamp(direction, 0, 3);
        var source = ClubSmashFrames[direction][ToolAnimationTimeline.ToolFrame(direction, progress)];
        if (float.IsNaN(source.Radians)) return new ToolPose { Hide = true, LocalRotation = Quaternion.identity };
        // The hilt (1, 15) of the 16-pixel sprite drawn at 4x lies (4, 60) from its corner, turned with it.
        float cos = Mathf.Cos(source.Radians), sin = Mathf.Sin(source.Radians);
        float hiltX = source.X + 4f * cos - 60f * sin;
        float hiltY = source.Y + 4f * sin + 60f * cos;
        return new ToolPose
        {
            LocalPosition = new Vector3((hiltX - 32f) / 64f, -(hiltY + 32f) / 64f, 0f),
            LocalRotation = Quaternion.Euler(0f, 0f, -source.Radians * Mathf.Rad2Deg),
            SortingOrder = direction == 0 ? 20 : 27,
            FlipX = false,
            OverrideSprite = slot?.GetHeldSprite(direction)
        };
    }

    // MeleeWeapon.drawDuringUse for a defense sword's special, about the hilt. Unity directions as above.
    private static readonly (float X, float Y, float Radians)[] BlockFrames =
        { (12f, 4f, -5.105088f), (56f, -4f, -3f * Pi / 16f), (56f, -44f, -1.767146f), (8f, -4f, 3f * Pi / 16f) };

    /// <summary>The sword held across the body while it blocks, turned over facing left.</summary>
    internal static ToolPose BlockPose(int direction, InventorySlot slot)
    {
        direction = Mathf.Clamp(direction, 0, 3);
        var (x, y, radians) = BlockFrames[direction];
        return new ToolPose
        {
            LocalPosition = new Vector3((x - 32f) / 64f, -(y + 32f) / 64f, 0f),
            LocalRotation = Quaternion.Euler(0f, 0f, -radians * Mathf.Rad2Deg),
            SortingOrder = direction == 2 ? 20 : 27,
            FlipX = direction == 3,
            OverrideSprite = slot?.GetHeldSprite(direction)
        };
    }

    private static ToolPose DaggerPose(int direction, float progress, InventorySlot slot)
    {
        FramePose source = DaggerFrames[direction][progress < 0.5f ? 0 : 1];
        return new ToolPose
        {
            LocalPosition = new Vector3((source.X - 32f) / 64f, -(source.Y + 32f) / 64f, 0f),
            LocalRotation = Quaternion.Euler(0f, 0f, -source.Angle),
            // Facing up the blade is behind the farmer, otherwise in front.
            SortingOrder = direction == 2 ? 20 : 27,
            FlipX = false,
            OverrideSprite = slot?.GetHeldSprite(direction)
        };
    }

    public virtual ToolPose CalculatePose(int direction, float progress, InventorySlot slot)
    {
        direction = Mathf.Clamp(direction, 0, 3);
        if (slot?.itemData is MeleeWeaponData { weaponType: MeleeWeaponType.Dagger })
            return DaggerPose(direction, progress, slot);
        int frame = ToolAnimationTimeline.SwordFrame(progress);

        if (direction == 3)
        {
            // drawDuringUse facing left draws with FlipHorizontally but keeps the origin (1, 15):
            // the flipped image hangs 14 source px (56 screen px) right of the draw point along
            // the blade's rotation, where Unity's flipX keeps the hilt on the pivot instead.
            FramePose leftSource = Frames[3][frame];
            float radians = leftSource.Angle * Mathf.Deg2Rad;
            float hiltX = leftSource.X + 56f * Mathf.Cos(radians);
            float hiltY = leftSource.Y + 56f * Mathf.Sin(radians);
            return new ToolPose
            {
                LocalPosition = new Vector3((hiltX - 32f) / 64f, -(hiltY + 32f) / 64f, 0f),
                LocalRotation = Quaternion.Euler(0f, 0f, -leftSource.Angle),
                SortingOrder = frame < 3 ? 20 : 27,
                FlipX = true,
                OverrideSprite = slot?.GetHeldSprite(direction)
            };
        }

        FramePose source = Frames[direction][frame];

        // Body is centred at playerPosition + (32,-32)
        // in source screen pixels. Unity sprites use 64 screen pixels per unit.
        return new ToolPose
        {
            LocalPosition = new Vector3((source.X - 32f) / 64f,
                -(source.Y + 32f) / 64f, 0f),
            LocalRotation = Quaternion.Euler(0f, 0f, -source.Angle),
            SortingOrder = direction == 2 ? 20 : direction == 0 ? 27
                : frame < 3 ? 20 : 27,
            FlipX = false,
            OverrideSprite = slot?.GetHeldSprite(direction)
        };
    }
}
