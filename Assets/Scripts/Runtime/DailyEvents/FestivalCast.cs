using System;
using System.Collections.Generic;
using System.Linq;
using DailyEvents;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Places the festival cast independently of villagers' normal routes. Like Event.command_loadActors,
/// each tile of the map's "Set-Up" layer from the character sheet marks one villager: tile index / 4
/// is their place in Data/Characters and tile index % 4 the way they face. Anyone the map does not
/// place stands on open tiles near the farmer.
/// </summary>
internal sealed class FestivalCast : MonoBehaviour
{
    // Data/Characters key order, which the character sheet's rows (four facings each) follow.
    private static readonly string[] CharacterOrder =
    {
        "Abigail", "Caroline", "Clint", "Demetrius", "Willy", "Elliott", "Emily", "Evelyn", "George", "Gus",
        "Haley", "Harvey", "Jas", "Jodi", "Alex", "Kent", "Leah", "Lewis", "Linus", "Marlon", "Marnie", "Maru",
        "Pam", "Penny", "Pierre", "Robin", "Sam", "Sebastian", "Shane", "Vincent", "Wizard", "Dwarf", "Sandy",
        "Krobus", "Leo", "???", "Bear", "Birdie", "Bouncer", "Gil", "Governor", "Grandpa", "Gunther", "Henchman",
        "Mister Qi", "Morris", "Old Mariner", "Welwick"
    };
    private const string SetUpLayer = "Set-Up", CharacterSheetTile = "_characters_";

    private readonly List<(string Name, Transform Transform)> actors = new();
    private int year;

    private void OnDestroy()
    {
        foreach (var actor in actors)
            if (actor.Transform != null) Destroy(actor.Transform.gameObject);
    }

    internal static void Populate(GameLocation map, DailyEventDefinition entry, IReadOnlyList<string> villagers,
        OnlineDailyEventStatus progress, Vector2 standing, int year)
    {
        var cast = map.GetComponent<FestivalCast>();
        if (cast == null) cast = map.gameObject.AddComponent<FestivalCast>();
        if (cast.year == year) return;
        cast.year = year;
        foreach (var actor in cast.actors) Destroy(actor.Transform.gameObject);
        cast.actors.Clear();

        var catalog = Resources.Load<NpcCatalog>("NpcCatalog");
        if (catalog == null) return;
        var placed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, world, facing) in Markers(map, SetUpLayer))
        {
            // Leo only comes to the mainland once he has moved there.
            if (name == "Leo" || !placed.Add(name)) continue;
            var definition = catalog.characters.Find(npc => npc.name == name);
            Sprite sprite = FacingFrame(definition?.animationFrames, facing);
            if (sprite == null) { placed.Remove(name); continue; }
            cast.Spawn(map, name, sprite, world);
        }
        var tiles = OpenTiles(map, NpcPathfinder.WorldToTile(standing)).GetEnumerator();
        var names = entry.people.Select(name => name switch
        {
            "%secretsanta" => progress.secretRecipient,
            "%secretgiver" => progress.secretGiver,
            _ => name
        });
        if (entry.crowd) names = names.Concat(villagers.Where(name => name != progress.secretGiver ||
            entry.activity != "exchange"));
        foreach (string name in names.Where(name => !string.IsNullOrEmpty(name) && !placed.Contains(name))
                     .Distinct(StringComparer.Ordinal))
        {
            var definition = catalog.characters.Find(npc => npc.name == name);
            Sprite sprite = NpcSprites.CharacterIdle(definition?.animationFrames);
            sprite ??= NpcSprites.AtWorldScale(Resources.Load<FestivalPortraits>("DailyEvents/FestivalPortraits")?.Find(name));
            if (sprite == null) continue;
            if (!tiles.MoveNext()) break;
            cast.Spawn(map, name, sprite, map.TileCenter(tiles.Current.x, tiles.Current.y));
        }
        tiles.Dispose();
    }

    private void Spawn(GameLocation map, string name, Sprite sprite, Vector3 tileCenter)
    {
        var actor = new GameObject(name);
        actor.transform.SetParent(map.transform);
        actor.transform.position = tileCenter + NpcSprites.FeetOffset;
        var renderer = actor.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = WorldSortOrder.GetOrder(tileCenter.y);
        actors.Add((name, actor.transform));
    }

    /// <summary>
    /// Event "loadActors MainEvent": the cast already standing on <paramref name="map"/> moves to the
    /// places and facings the <paramref name="layerName"/> layer marks for the festival's main event.
    /// </summary>
    internal static void MoveToLayer(GameLocation map, string layerName)
    {
        var cast = map != null ? map.GetComponent<FestivalCast>() : null;
        if (cast == null) return;
        var catalog = Resources.Load<NpcCatalog>("NpcCatalog");
        foreach (var (name, world, facing) in Markers(map, layerName))
        {
            int index = cast.actors.FindIndex(actor => actor.Name == name);
            if (index < 0 || cast.actors[index].Transform == null) continue;
            Transform actor = cast.actors[index].Transform;
            actor.position = world + NpcSprites.FeetOffset;
            var renderer = actor.GetComponent<SpriteRenderer>();
            Sprite frame = FacingFrame(catalog?.characters.Find(npc => npc.name == name)?.animationFrames, facing);
            if (renderer == null) continue;
            if (frame != null) renderer.sprite = frame;
            renderer.sortingOrder = WorldSortOrder.GetOrder(world.y);
        }
    }

    /// <summary>The festival actor standing in for <paramref name="name"/>, or null.</summary>
    internal Transform Find(string name) => actors.Find(actor => actor.Name == name).Transform;

    /// <summary>Starts (or stops) the named villagers walking around, as the egg hunt's contestants do.</summary>
    internal static void SetWandering(GameLocation map, string[] names, bool wandering)
    {
        var cast = map != null ? map.GetComponent<FestivalCast>() : null;
        if (cast == null) return;
        var catalog = Resources.Load<NpcCatalog>("NpcCatalog");
        foreach (var (name, actor) in cast.actors)
        {
            if (actor == null || System.Array.IndexOf(names, name) < 0) continue;
            if (wandering) FestivalWanderer.Begin(actor, catalog?.characters.Find(npc => npc.name == name)?.animationFrames);
            else FestivalWanderer.Stop(actor);
        }
    }

    /// <summary>The villagers a marker layer places: name, tile centre and facing (0 up, 1 right, 2 down, 3 left).</summary>
    private static IEnumerable<(string Name, Vector3 World, int Facing)> Markers(GameLocation map, string layerName)
    {
        var layer = map.transform.Find(layerName)?.GetComponent<Tilemap>();
        if (layer == null) yield break;
        BoundsInt bounds = layer.cellBounds;
        foreach (Vector3Int cell in bounds.allPositionsWithin)
        {
            string tileName = layer.GetTile(cell)?.name;
            if (tileName == null) continue;
            int at = tileName.IndexOf(CharacterSheetTile, StringComparison.OrdinalIgnoreCase);
            if (at < 0 || !int.TryParse(tileName.Substring(at + CharacterSheetTile.Length), out int index)) continue;
            int character = index / 4;
            if (character < 0 || character >= CharacterOrder.Length) continue;
            yield return (CharacterOrder[character], layer.GetCellCenterWorld(cell), index % 4);
        }
    }

    /// <summary>The idle frame for a facing: down row 0, right row 1, up row 2, left row 3 of the sheet.</summary>
    private static Sprite FacingFrame(Sprite[] importedFrames, int facing)
    {
        Sprite[] frames = NpcSprites.CharacterFrames(importedFrames);
        int frame = facing switch { 0 => 8, 1 => 4, 3 => 12, _ => 0 };
        return frames.Length > frame ? frames[frame] : frames.Length > 0 ? frames[0] : null;
    }

    internal static IEnumerable<Vector2Int> OpenTiles(GameLocation map, Vector2Int origin)
    {
        var back = map.transform.Find("Back")?.GetComponent<Tilemap>();
        var colliders = new Collider2D[8];
        var filter = new ContactFilter2D { useTriggers = false };
        for (int radius = 2; radius <= 12; radius += 2)
        {
            for (int y = -radius; y <= radius; y += 2)
            for (int x = -radius; x <= radius; x += 2)
            {
                if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) != radius) continue;
                Vector2Int tile = origin + new Vector2Int(x, y);
                Vector3 position = map.TileCenter(tile.x, tile.y);
                if (back != null && !back.HasTile(back.WorldToCell(position))) continue;
                if (map.IsCollidingWithWarp(tile.x, tile.y) != null) continue;
                if (Physics2D.OverlapCircle(position, 0.28f, filter, colliders) == 0) yield return tile;
            }
        }
    }

    internal static bool TryFind(GameLocation map, Vector2? pointer, Vector2 standing, Vector2 facing,
        out string name)
    {
        name = null;
        var cast = map.GetComponent<FestivalCast>();
        if (cast == null) return false;
        float best = 2.2f * 2.2f;
        foreach (var actor in cast.actors)
        {
            Vector2 position = actor.Transform.position;
            Vector2 offset = position - standing;
            if (offset.sqrMagnitude >= best) continue;
            if (pointer.HasValue)
            {
                Vector2 delta = pointer.Value - position;
                if (Mathf.Abs(delta.x) > 0.65f || delta.y < -0.35f || delta.y > 1.8f) continue;
            }
            else if (Vector2.Dot(offset.normalized, facing) < 0.35f) continue;
            best = offset.sqrMagnitude;
            name = actor.Name;
        }
        return name != null;
    }
}
