using System;
using UnityEngine;

/// <summary>
/// Serializable Warp representation.
/// Holds tile coordinates and target destination info.
/// </summary>
[Serializable]
public sealed class LocationWarp
{
    [Tooltip("Tile X coordinate in the current location")]
    public int x;

    [Tooltip("Tile Y coordinate in the current location")]
    public int y;

    [Tooltip("Target location name (e.g. FarmHouse, FarmCave, BusStop, Farm)")]
    public string targetName = string.Empty;

    [Tooltip("Tile X coordinate in target location")]
    public int targetX;

    [Tooltip("Tile Y coordinate in target location")]
    public int targetY;

    [Tooltip("Whether to flip farmer facing direction")]
    public bool flipFarmer;

    [Tooltip("Warp is only for NPCs")]
    public bool npcOnly;

    [Tooltip("Whether this warp is a door entrance")]
    public bool isDoor;

    [Tooltip("Door action read from a map tile rather than the map Warp property")]
    public bool fromMapAction;

    public bool hasOpeningHours;
    public int opensAt;
    public int closesAt;

    public LocationWarp() { }

    public LocationWarp(int x, int y, string targetName, int targetX, int targetY, bool flipFarmer = false, bool npcOnly = false)
    {
        this.x = x;
        this.y = y;
        this.targetName = targetName;
        this.targetX = targetX;
        this.targetY = targetY;
        this.flipFarmer = flipFarmer;
        this.npcOnly = npcOnly;
    }

    /// <summary>
    /// Converts map tile coordinates (x, y) to Unity world position (center of tile).
    /// The map builder puts map tile (X, Y) in Unity cell (X, -Y).
    /// </summary>
    public Vector3 WorldPosition => new Vector3(x + 0.5f, 0.5f - y, 0f);

    // MapDoorCatalogBuilder already moves Buildings-layer actions one tile down
    // to the farmer's standing tile. Adding another tile here triggers too early.
    public Vector2 DoorContactPosition => WorldPosition;

    // GameLocation.isCollidingWithWarp tests the farmer's bounding box (48x32 of a 64 px tile) at
    // the position they are about to step to, so a doorway catches a farmer walking into it
    // anywhere across its width, and a warp behind a wall or map edge is reached by walking at it.
    private static readonly Vector2 FarmerFootprint = new(0.75f, 0.5f);
    // About one step: enough to reach an exit behind the bottom wall, not so far that a door
    // opens before the farmer reaches it.
    private const float StepLookAhead = 0.2f;

    /// <summary>The farmer's footprint, one step ahead in their direction of travel, overlaps this tile.</summary>
    public bool Touches(Vector2 standingPosition, Vector2 movement)
    {
        Vector2 ahead = standingPosition + (movement.sqrMagnitude > 0.0001f ? movement.normalized * StepLookAhead : Vector2.zero);
        var feet = new Rect(ahead - FarmerFootprint * 0.5f, FarmerFootprint);
        return feet.Overlaps(new Rect(x, -y, 1f, 1f));
    }

    public bool IsWithinDoorInteractionRange(Vector2 standingPosition, bool pointerAction)
    {
        Vector2 offset = standingPosition - DoorContactPosition;
        return Mathf.Abs(offset.y) <= 0.65f &&
               Mathf.Abs(offset.x) <= (pointerAction ? 1.1f : 0.55f);
    }

    public bool ContainsDoorPointer(Vector2 pointer)
    {
        int tileX = Mathf.FloorToInt(pointer.x);
        int tileY = -Mathf.FloorToInt(pointer.y);
        if (tileX != x) return false;
        return fromMapAction && isDoor
            ? tileY >= y - 2 && tileY <= y - 1
            : tileY == y;
    }

    /// <summary>
    /// Converts target map tile coordinates to Unity world spawn position.
    /// </summary>
    public Vector3 TargetWorldPosition => new Vector3(targetX + 0.5f, 0.5f - targetY, 0f);

    /// <summary>
    /// Checks movement through a warp tile. Map action doors are entered from below.
    /// </summary>
    public bool CanPass(Vector2 movement, Vector2 facing)
    {
        if (npcOnly || !IsOpenAtCurrentTime()) return false;
        if (!isDoor) return true;

        if (fromMapAction) return movement.y > 0.05f;

        // Entering house/cave -> player must be moving or facing UP into the doorway
        // "Greenhouse" spells its house in lower case.
        if (targetName.IndexOf("house", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            targetName.Contains("Cave"))
        {
            return movement.y > 0.05f;
        }

        // Exiting house/cave back outside -> player must be moving or facing DOWN through the doorway
        return movement.y < -0.05f;
    }

    public bool IsOpenAtCurrentTime()
    {
        if (!hasOpeningHours) return true;
        if (DayClosedReason() != null) return false;
        FarmDayClock clock = FarmDayClock.Instance;
        int time = clock == null ? 600 : clock.TimeOfDay;
        return time >= opensAt && time < closesAt;
    }

    /// <summary>
    /// GameLocation.lockedDoorWarp: a festival before 19:00 locks every such door (not in the desert),
    /// and Pierre's shuts on Wednesdays until the Community Center is restored.
    /// </summary>
    private string DayClosedReason()
    {
        FarmDayClock clock = FarmDayClock.Instance;
        if (clock == null) return null;
        var date = clock.Date;
        string here = LocationManager.Instance?.CurrentLocation?.LocationName;
        if (here != "Desert" && StoresClosedForFestival(date))
            return "Cửa đã khóa. Hình như mọi người đều đi dự lễ hội cả rồi.";
        if (targetName == "SeedShop" && date.DayOfSeason % 7 == 3 &&
            UnityEngine.Object.FindFirstObjectByType<OnlineGameState>()?.Snapshot?.milestones?.HasSeen("community_opening") != true)
            return "Có tấm biển ghi: \"Đóng cửa vào thứ Tư\".";
        return null;
    }

    private static bool StoresClosedForFestival(DailyEvents.FarmDate date)
    {
        foreach (var entry in DailyEventAssets.Calendar.Events)
            if (entry.kind == "festival" && entry.id != "night_market" && entry.start < 1900 && entry.IsDue(date))
                return true;
        return false;
    }

    /// <summary>Formats a 24h clock integer as Vietnamese time (900 -> 9:00, 1700 -> 17:00).</summary>
    public static string FormatTime(int time) => $"{time / 100 % 24}:{time % 100:00}";

    /// <summary>The locked door notice (Strings\Locations:LockedDoor_OpenRange and the day closures).</summary>
    public string GetLockedMessage()
    {
        string closed = hasOpeningHours ? DayClosedReason() : null;
        if (closed != null) return closed;
        if (hasOpeningHours)
            return $"Cửa đã khóa. Mở cửa từ {FormatTime(opensAt)} đến {FormatTime(closesAt)}.";
        return "Cửa đã khóa.";
    }
}
