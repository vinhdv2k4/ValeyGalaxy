using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// The museum's counter (LibraryMuseum.performAction): "Gunther" at (3, 9), who stands behind it at (3, 8), offers to
/// take a donation when the bag holds a piece the museum lacks and hands out the rewards of the collection; "Rearrange"
/// at (2, 9) moves the pieces when there is nothing to donate.
/// </summary>
internal static class MuseumCounter
{
    internal static readonly Vector2Int GuntherTile = new(3, 8);
    private static readonly Vector2Int CounterTile = new(3, 9), RearrangeTile = new(2, 9);
    private const string Location = "ArchaeologyHouse";
    private const float Reach = 2.2f;

    /// <summary>The action button at the counter or on Gunther.</summary>
    internal static bool TryUse(Vector2? pointer, Vector3 standing, Vector2 facing, PlayerInventory inventory,
        OnlineGameState online)
    {
        if (online?.Snapshot == null || !IsAt(CounterTile, pointer, standing, facing, 0.6f) && !IsAt(GuntherTile, pointer, standing, facing, 0.8f))
            return false;
        Talk(online, inventory);
        return true;
    }

    /// <summary>The "Rearrange" tile beside him.</summary>
    internal static bool TryRearrange(Vector2? pointer, Vector3 standing, Vector2 facing, PlayerInventory inventory,
        OnlineGameState online)
    {
        if (online?.Snapshot == null || !IsAt(RearrangeTile, pointer, standing, facing, 0.6f) || HasDonation(online.Snapshot, inventory) ||
            !(online.Snapshot.museumDonations?.Length > 0)) return false;
        NpcConversation.ShowChoices("Bạn có muốn sắp xếp lại bảo tàng không?", new List<(string, Action)>
        {
            ("Có", () => MuseumMenu.Open(online, donating: false)),
            ("Không", () => { })
        });
        return true;
    }

    private static bool IsAt(Vector2Int tile, Vector2? pointer, Vector3 standing, Vector2 facing, float size)
    {
        var location = LocationManager.Instance?.CurrentLocation;
        if (location == null || location.LocationName != Location) return false;
        // Gunther is reached over his counter.
        Vector2 at = location.TileCenter(tile.x, tile.y), counter = location.TileCenter(tile.x, CounterTile.y);
        if (((Vector2)standing - counter).sqrMagnitude > Reach * Reach) return false;
        Vector2 target = pointer ?? (Vector2)standing + (facing.sqrMagnitude > 0.001f ? facing.normalized : Vector2.up);
        return (target - at).sqrMagnitude <= size * size;
    }

    /// <summary>LibraryMuseum.gunther. His lines are Data/ExtraDialogue's.</summary>
    private static void Talk(OnlineGameState online, PlayerInventory inventory)
    {
        var snapshot = online.Snapshot;
        var options = new List<(string, Action)>();
        if (HasDonation(snapshot, inventory)) options.Add(("Quyên góp cho bảo tàng", () => MuseumMenu.Open(online, donating: true)));
        if (snapshot.museumRewards?.Length > 0) options.Add(("Nhận phần thưởng", online.OpenMuseumRewards));
        if (options.Count > 0)
        {
            options.Add(("Rời đi", () => { }));
            NpcConversation.ShowServiceChoices(options);
            return;
        }
        string line = snapshot.achievements != null && Array.IndexOf(snapshot.achievements, 5) >= 0
            ? "The museum looks amazing! Thanks again for all your help."
            : snapshot.milestones?.HasSeen("artifactFound") == true
                ? "It doesn't seem like you have anything to donate to the museum. Better get out there and do some treasure hunting, huh?"
                : "Hello there! Welcome to the Stardew Valley Archaeological Office.#$b#Uh... This is embarrassing, but the previous curator made off with the entire collection. We don't have any artifacts for display.#$b#But I'm hoping to remedy that soon! Hey, if you find any artifacts or minerals out there... would you let me know?";
        NpcConversation.ShowPages("Gunther", line.Split("#$b#").Select(page => new NpcDialoguePage(page, 0)).ToList());
    }

    /// <summary>doesFarmerHaveAnythingToDonate.</summary>
    internal static bool HasDonation(OnlineGameSnapshot snapshot, PlayerInventory inventory)
    {
        for (int i = 0; inventory != null && i < inventory.TotalCapacity; i++)
        {
            var slot = inventory.GetSlot(i);
            if (slot != null && !slot.IsEmpty && slot.Data != null && MuseumPieces.CanDonate(slot.Data.itemId, snapshot.museumDonations))
                return true;
        }
        return false;
    }
}
