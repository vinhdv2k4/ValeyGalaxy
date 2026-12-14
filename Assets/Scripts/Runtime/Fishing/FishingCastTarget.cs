using UnityEngine;

/// <summary>Where a cast lands: the aimed spot, or the nearest water in front of the farmer.</summary>
internal static class FishingCastTarget
{
    internal static bool TryFindWaterLanding(WaterDetector waterDetector, Vector3 origin, Vector2 direction, float preferredDistance, out Vector3 landing)
    {
        landing = default;
        if (waterDetector == null) return false;

        // 1. Direct candidate
        Vector3 candidate = origin + (Vector3)(direction * preferredDistance);
        // FishPond.isTileFishable: a Fish Pond's inner water takes the bobber too.
        bool IsWater(Vector3 point) => waterDetector.IsWater(point) || FishPondView.IsFishable(point);
        if (IsWater(candidate))
        {
            landing = candidate;
            return true;
        }

        // 2. Wide search in the forward cone/quadrant to accommodate pond boundaries,
        // shorelines, and vertical cliff offsets when casting left/right or up/down:
        Vector2 perp = new Vector2(-direction.y, direction.x);
        float bestDistDiff = float.MaxValue;
        bool found = false;

        // Scan distances from 0.8f up to preferredDistance + 1.6f
        for (float d = 0.8f; d <= preferredDistance + 1.6f; d += 0.35f)
        {
            // Scan lateral offsets (perpendicular to cast direction)
            for (float lat = -1.5f; lat <= 1.5f; lat += 0.35f)
            {
                Vector3 testPt = origin + (Vector3)(direction * d + perp * lat);
                if (IsWater(testPt))
                {
                    float diff = Mathf.Abs(d - preferredDistance) + Mathf.Abs(lat) * 0.6f;
                    if (diff < bestDistDiff)
                    {
                        bestDistDiff = diff;
                        landing = testPt;
                        found = true;
                    }
                }
            }
        }

        return found;
    }
}
