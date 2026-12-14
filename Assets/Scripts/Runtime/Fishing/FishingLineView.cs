using UnityEngine;

/// <summary>
/// The fishing line (FishingRod.draw): taut while the fish fights, otherwise a cubic curve that
/// sags below the bobber while it floats and only a little while it flies or is pulled back.
/// </summary>
internal static class FishingLineView
{
    internal static void Draw(LineRenderer fishingLine, Vector3 rodTip, Vector3 bobber, FishingController.FishingState state,
        float farmerY, bool facingUp)
    {
        Vector3 bobberPoint = bobber + Vector3.up * 0.08f;
        if (state == FishingController.FishingState.Minigame)
        {
            fishingLine.positionCount = 2;
            fishingLine.SetPosition(0, rodTip);
            fishingLine.SetPosition(1, bobberPoint);
        }
        else
        {
            Vector3 d = bobberPoint - rodTip;
            float sag = state is FishingController.FishingState.Waiting or FishingController.FishingState.Biting ? 6f / 5f : 2f / 5f;
            Vector3 p1 = rodTip + new Vector3(d.x / 3f, d.y * 2f / 3f, 0f);
            Vector3 p2 = rodTip + new Vector3(d.x * 2f / 3f, d.y * sag, 0f);
            const int segments = 40;
            fishingLine.positionCount = segments + 1;
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments, u = 1f - t;
                fishingLine.SetPosition(i, u * u * u * rodTip + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * bobberPoint);
            }
        }

        // The line is drawn in front of the farmer, except when casting upward (behind).
        int playerOrder = WorldSortOrder.GetOrder(farmerY);
        fishingLine.sortingOrder = facingUp ? playerOrder - 1
            : Mathf.Max(playerOrder, WorldSortOrder.GetOrder(bobber.y)) + 15;
    }
}
