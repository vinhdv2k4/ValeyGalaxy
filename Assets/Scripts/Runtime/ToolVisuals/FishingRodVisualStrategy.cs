using UnityEngine;

/// <summary>
/// Port of the FishingRod branches of Game1.drawTool. The rod is a 48x48 piece of tools.png (row 288 sideways,
/// 336 up and down, one column for each frame of the cast) in grey, tinted by its kind. Offsets are its top
/// left corner from Farmer.Position in screen pixels, y down.
/// </summary>
public sealed class FishingRodVisualStrategy : IToolVisualStrategy
{
    private const int Size = 48, SideRow = 288, FrontRow = 336, ReelRow = 240;
    /// <summary>While fishing the rod shows column 5 ("rectangle.X += (5 - index) * 48"), and 6 when reeling.</summary>
    private const int LineOut = 5, Reel = 6;

    private static readonly Vector2[] SideCast =
    {
        new(-64f, -160f), new(-64f, -152f), new(-64f, -152f), new(-72f, -160f), new(-64f, -156f)
    };

    // FishingRod.getColor: Goldenrod, OliveDrab, White, Violet.
    private static readonly Color[] Colors =
    {
        new Color32(218, 165, 32, 255), new Color32(107, 142, 35, 255), Color.white, new Color32(238, 130, 238, 255)
    };

    internal static Color ColorOf(int level) => level >= 0 && level < Colors.Length ? Colors[level] : Color.white;

    public ToolPose CalculatePose(int direction, float progress, InventorySlot slot) =>
        Pose(direction, FishingPose.None, ToolAnimationTimeline.FishingFrame(progress));

    /// <summary>The rod facing 0 down, 1 right, 2 up, 3 left. <paramref name="frame"/> is the cast's frame when no pose is held.</summary>
    internal static ToolPose Pose(int direction, FishingPose pose, int frame)
    {
        bool side = direction is 1 or 3;
        int column = frame, row = side ? SideRow : FrontRow;
        Vector2 corner = side ? SideCast[Mathf.Clamp(frame, 0, 4)] : new Vector2(direction == 2 ? -48f : -64f, -124f);
        // Facing up the rod is out of sight at the end of the cast and while waiting.
        bool hide = direction == 2 && (pose == FishingPose.None ? frame >= 3 : pose == FishingPose.Waiting);
        switch (pose)
        {
            case FishingPose.None: break;
            case FishingPose.Waiting:
                column = LineOut;
                if (side) corner = new Vector2(-64f, -152f);
                break;
            case FishingPose.Reeling:
                column = Reel;
                if (side) row = ReelRow;
                break;
            case FishingPose.ReelingHard:
                column = side ? Reel : 0;
                break;
            default:
                column = 0;
                break;
        }

        float x = (corner.x - 32f) / 64f;
        // Unity turns the sprite over about its top left pivot; XNA keeps the same place on the screen.
        if (direction == 3) x += Size / 16f;
        return new ToolPose
        {
            LocalPosition = new Vector3(x, -(corner.y + 32f) / 64f, 0f),
            LocalRotation = Quaternion.identity,
            SortingOrder = direction == 2 ? 20 : 27,
            FlipX = direction == 3,
            Hide = hide,
            OverrideSprite = AtlasSprites.FromTop(Resources.Load<NpcCatalog>("NpcCatalog")?.toolsAtlas,
                new RectInt(column * Size, row, Size, Size), new Vector2(0f, 1f))
        };
    }
}
