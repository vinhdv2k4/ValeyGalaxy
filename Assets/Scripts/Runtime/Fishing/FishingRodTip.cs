using UnityEngine;

/// <summary>
/// Where the rod tip is relative to the farmer (FishingRod.draw / getBobberStartLocation): one
/// offset per facing, per cast swing frame and per pose, in 4x screen pixels from Position.
/// </summary>
internal static class FishingRodTip
{
    /// <summary>The tip's place in the world, <paramref name="armY"/> (Farmer.armOffset.Y) lower.</summary>
    internal static Vector3 World(FishingController.FishingState state, Vector3 standing, Vector2 facing, int frame, float armY)
    {
        // Offsets are 4x screen pixels (y down) from the farmer's Position; the standing point
        // (bounding box centre) is Position + (32, 16). 64 pixels make one world unit.
        Vector2 offset = Offset(state, facing, frame);
        return standing + new Vector3((offset.x - 32f) / 64f, -(offset.y + armY - 16f) / 64f, 0f);
    }

    internal static Vector2 Offset(FishingController.FishingState state, Vector2 facing, int frame)
    {
        // Source facing: 0 = Up, 1 = Right, 2 = Down, 3 = Left
        int sdvDir;
        if (facing.y > 0.5f) sdvDir = 0;       // Up
        else if (facing.x > 0.5f) sdvDir = 1;  // Right
        else if (facing.x < -0.5f) sdvDir = 3; // Left
        else sdvDir = 2;                       // Down

        Vector2 sdvOffset;
        if (state == FishingController.FishingState.Minigame)
        {
            // Fighting the fish: the rod is held up close to the body and the line is straight.
            switch (sdvDir)
            {
                case 0: sdvOffset = new Vector2(25f, -92f); break;  // Up
                case 1: sdvOffset = new Vector2(28f, -104f); break; // Right
                case 2: sdvOffset = new Vector2(12f, -92f); break;  // Down
                case 3: default: sdvOffset = new Vector2(36f, -104f); break; // Left
            }
        }
        else if (state == FishingController.FishingState.Reeling)
        {
            // Pulling the bobber out of the water: the rod swings back over the shoulder.
            switch (sdvDir)
            {
                case 0: sdvOffset = new Vector2(22f, -92f); break;   // Up
                case 1: sdvOffset = new Vector2(-48f, -104f); break; // Right
                case 2: sdvOffset = new Vector2(8f, -92f); break;    // Down
                case 3: default: sdvOffset = new Vector2(112f, -104f); break; // Left
            }
        }
        else if (state is FishingController.FishingState.Casting or FishingController.FishingState.LandingCatch)
        {
            // Cast swing flight animation frames 0..4
            if (state == FishingController.FishingState.LandingCatch) frame = 0;
            switch (sdvDir)
            {
                case 0: // UP
                    switch (frame)
                    {
                        case 0: sdvOffset = new Vector2(22f, -92f); break;
                        case 1: sdvOffset = new Vector2(32f, -92f); break;
                        case 2: sdvOffset = new Vector2(36f, -24f); break;
                        case 3: sdvOffset = new Vector2(36f, -16f); break;
                        default: sdvOffset = new Vector2(36f, -32f); break;
                    }
                    break;
                case 1: // RIGHT
                    switch (frame)
                    {
                        case 0: sdvOffset = new Vector2(-48f, -104f); break;
                        case 1: sdvOffset = new Vector2(-16f, -116f); break;
                        case 2: sdvOffset = new Vector2(84f, -116f); break;
                        case 3: sdvOffset = new Vector2(112f, -52f); break;
                        default: sdvOffset = new Vector2(120f, -24f); break;
                    }
                    break;
                case 2: // DOWN
                    switch (frame)
                    {
                        case 0: sdvOffset = new Vector2(8f, -92f); break;
                        case 1: sdvOffset = new Vector2(22f, -92f); break;
                        case 2: sdvOffset = new Vector2(28f, -24f); break;
                        case 3: sdvOffset = new Vector2(28f, -8f); break;
                        default: sdvOffset = new Vector2(28f, 32f); break;
                    }
                    break;
                case 3: // LEFT
                default:
                    switch (frame)
                    {
                        case 0: sdvOffset = new Vector2(112f, -104f); break;
                        case 1: sdvOffset = new Vector2(80f, -116f); break;
                        case 2: sdvOffset = new Vector2(-20f, -116f); break;
                        case 3: sdvOffset = new Vector2(-48f, -52f); break;
                        default: sdvOffset = new Vector2(-56f, -24f); break;
                    }
                    break;
            }
        }
        else
        {
            // Fishing / Waiting / Bite / Minigame hold pose
            switch (sdvDir)
            {
                case 0: sdvOffset = new Vector2(28f, -76f); break;  // Up
                case 1: sdvOffset = new Vector2(120f, -48f); break; // Right
                case 2: sdvOffset = new Vector2(28f, 52f); break;   // Down
                case 3: default: sdvOffset = new Vector2(-56f, -48f); break; // Left
            }
        }

        return sdvOffset;
    }
}
