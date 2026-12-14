using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// The minecart network (MinecartTransport / Data/Minecarts "Default"): carts at the bus stop,
/// the mines, the town and the quarry, repaired by restoring the Community Center's Boiler Room.
/// Using a cart asks where to go and rides there; the quarry line also needs the Crafts Room's
/// bridge. Carts are found near the spot where a rider gets off, as the maps carry no cart data.
/// </summary>
internal static class Minecarts
{
    internal const string BoilerRoom = "boiler", CraftsRoom = "crafts";

    private sealed class Station
    {
        public string Name, Location;
        public int X, Y;
        public Vector2 Facing;
        public string Requires;
    }

    // Arrival tiles from MineCartMenu: where the rider steps off, facing away from the cart.
    private static readonly Station[] Stations =
    {
        new() { Name = "Trạm xe buýt", Location = "BusStop", X = 4, Y = 4, Facing = Vector2.down },
        new() { Name = "Hầm mỏ", Location = "Mine", X = 13, Y = 9, Facing = Vector2.right },
        new() { Name = "Thị trấn", Location = "Town", X = 105, Y = 80, Facing = Vector2.right },
        new() { Name = "Mỏ đá", Location = "Mountain", X = 124, Y = 12, Facing = Vector2.down, Requires = CraftsRoom }
    };

    // How far from the arrival tile the cart can be used, in tiles (the cart sits beside it).
    private const float Reach = 2.2f;

    /// <summary>The action button near a cart: the destination menu, or why the carts do not run.</summary>
    internal static bool TryUse(GameLocation location, Vector2? pointer, Vector3 standing)
    {
        if (location == null) return false;
        Station here = Stations.FirstOrDefault(station =>
            string.Equals(station.Location, location.LocationName, StringComparison.OrdinalIgnoreCase) &&
            Near(station, pointer ?? (Vector2)standing) && Near(station, standing));
        if (here == null) return false;

        if (!IsRestored(BoilerRoom))
        {
            NpcConversation.ShowNotice("Xe goòng đã hỏng từ lâu. Có lẽ cần ai đó sửa Phòng Lò Hơi trong Nhà văn hóa.");
            return true;
        }
        var options = new List<(string, Action)>();
        foreach (Station station in Stations)
        {
            if (station == here || station.Requires != null && !IsRestored(station.Requires)) continue;
            Station target = station;
            options.Add((station.Name, () => Ride(target)));
        }
        options.Add(("Thôi", () => { }));
        NpcConversation.ShowChoices("Chọn điểm đến", options);
        return true;
    }

    private static void Ride(Station station)
    {
        InputController.SuppressWorldUseAfterModal();
        GameAudio.Play("minecartLoop");
        LocationManager.Instance?.WarpFarmer(station.Location, station.X, station.Y, station.Facing);
    }

    private static bool Near(Station station, Vector2 point)
    {
        // Map tile (X, Y) is Unity cell (X, -Y), as LocationWarp.WorldPosition.
        var center = new Vector2(station.X + 0.5f, 0.5f - station.Y);
        return (point - center).sqrMagnitude <= Reach * Reach;
    }

    /// <summary>A Community Center room's reward has arrived (the morning after it was restored).</summary>
    internal static bool IsRestored(string room) => CommunityRewardScenes.RewardArrived(room);
}
