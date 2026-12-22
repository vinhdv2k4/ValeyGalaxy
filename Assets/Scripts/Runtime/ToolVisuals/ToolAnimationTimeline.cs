using UnityEngine;

/// <summary>
/// The frame of an action from PlayerAnimationController.ActionProgress, which counts the frames evenly
/// (1.5 of 5 is 0.3); how long each lasts is FarmerFrames' business.
/// </summary>
public static class ToolAnimationTimeline
{
    public static int ToolFrame(int direction, float progress) => Frame(progress, 5);

    public static int WateringFrame(float progress) => Frame(progress, 4);

    public static int SwordFrame(float progress) => Frame(progress, 6);

    public static int FishingFrame(float progress) => Frame(progress, 5);

    private static int Frame(float progress, int count) => Mathf.Clamp((int)(progress * count + 0.0001f), 0, count - 1);
}
