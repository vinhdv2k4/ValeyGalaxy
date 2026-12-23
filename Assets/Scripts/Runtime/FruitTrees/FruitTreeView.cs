using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Tilemaps;

[Serializable]
public sealed class OnlineFruitTree
{
    public string location;
    public int x, y, sapling, daysUntilMature, growthStage, fruitsOnTree;
    // FruitTree.struckByLightningCountdown: days left bearing coal, the tree drawn grey.
    public int lightningDays;
    public float health;
    public bool stump, flipped, greenHouseTileTree;
}

/// <summary>An item lying by a fruit tree that did not fit in the bag (picked up by walking to it).</summary>
[Serializable]
public sealed class OnlineFruitTreeDrop
{
    public string location, itemId;
    public int x, y, amount;
}

/// <summary>A fruit tree could not grow overnight (FruitTree.dayUpdate's "UI:FruitTree_Warning").</summary>
[Serializable]
public sealed class OnlineFruitTreeWarning
{
    public int day;
    public string fruit;
}

/// <summary>
/// The fruit trees saved on the server, drawn on the Farm and in the Greenhouse (FruitTree.draw),
/// planted from a sapling, shaken with the action button and chopped with the axe.
/// </summary>
internal sealed class FruitTreeView : MonoBehaviour
{
    private static readonly Dictionary<string, int> Saplings = new()
    {
        ["cherry_sapling"] = 628, ["apricot_sapling"] = 629, ["orange_sapling"] = 630,
        ["peach_sapling"] = 631, ["pomegranate_sapling"] = 632, ["apple_sapling"] = 633,
    };

    // Data/fruitTrees: sapling → sprite row and fruit (springobjects index).
    internal static readonly Dictionary<int, (int Row, int Fruit)> Kinds = new()
    {
        [628] = (0, 638), [629] = (1, 634), [630] = (2, 635), [631] = (3, 636), [632] = (4, 637), [633] = (5, 613),
    };

    private static OnlineGameSnapshot lastSnapshot;
    private static bool requestPending;
    // A request cut off by a scene change (back to the title) never answers: start each scene unblocked.
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPendingOnSceneLoad() =>
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (_, _) => requestPending = false;
    private readonly Dictionary<Vector2Int, FruitTreeActor> actors = new();
    private GameLocation map;
    private Transform display, dropsRoot;
    private string dropsShown;
    private float nextPickupAt, nextFullNoticeAt;

    internal static Texture2D Sheet => Resources.Load<NpcCatalog>("NpcCatalog")?.fruitTreesAtlas;

    internal static bool IsMap(string location) => LandSlots.IsFarmland(location) || location == GreenhouseSoil.Location;

    internal static void Refresh(GameLocation location, OnlineGameSnapshot snapshot)
    {
        if (snapshot != null) lastSnapshot = snapshot;
        ShowGrowthWarning(lastSnapshot);
        // Other outdoor maps hold no fruit trees but show what lies on the ground there (critter shakes), and so does
        // any room where something was left for want of space in the bag (a machine picked up, a bomb).
        if (location == null || lastSnapshot == null || !IsMap(location.LocationName) && !location.IsOutdoors &&
            location.GetComponent<FruitTreeView>() == null &&
            lastSnapshot.fruitTreeDrops?.Any(drop => drop.location == location.LocationName) != true) return;
        var view = location.GetComponent<FruitTreeView>();
        if (view == null) view = location.gameObject.AddComponent<FruitTreeView>();
        view.map = location;
        view.Redraw();
    }

    private static int warnedDay;

    /// <summary>
    /// FruitTree.dayUpdate on a tree that cannot grow: broadcastGlobalMessage("UI:FruitTree_Warning",
    /// only_show_if_empty) with the fruit's name, a plain HUD message that morning when none is up.
    /// The wording is ours (the string table is not in the project).
    /// </summary>
    private static void ShowGrowthWarning(OnlineGameSnapshot snapshot)
    {
        OnlineFruitTreeWarning warning = snapshot?.fruitTreeWarning;
        if (warning == null || string.IsNullOrEmpty(warning.fruit) || warning.day != snapshot.gameDay ||
            warnedDay == warning.day) return;
        warnedDay = warning.day;
        if (!HudToast.IsEmpty) return;
        var online = LocationManager.LocalFarmerComponent<OnlineGameState>();
        string fruit = online != null ? online.ResolveItem(warning.fruit)?.displayName : null;
        HudToast.Show($"Một cây {(string.IsNullOrEmpty(fruit) ? "ăn quả" : fruit)} của bạn không lớn được vì có vật cản xung quanh.");
    }

    /// <summary>Season drawn: the Greenhouse is always summer (greenHouseTree), else the farm's.</summary>
    internal static int SeasonFor(GameLocation map)
    {
        if (map != null && map.LocationName == GreenhouseSoil.Location) return 1;
        int day = FarmDayClock.Instance != null ? FarmDayClock.Instance.Day : lastSnapshot?.gameDay ?? 1;
        return (Mathf.Max(1, day) - 1) / 28 % 4;
    }

    private void Redraw()
    {
        if (display == null)
        {
            display = new GameObject("Fruit Trees").transform;
            display.SetParent(map.transform, false);
        }
        var trees = (lastSnapshot.fruitTrees ?? Array.Empty<OnlineFruitTree>())
            .Where(tree => tree.location == map.LocationName).ToList();
        var seen = new HashSet<Vector2Int>();
        foreach (OnlineFruitTree tree in trees)
        {
            var tile = new Vector2Int(tree.x, tree.y);
            seen.Add(tile);
            if (!actors.TryGetValue(tile, out var actor) || actor == null)
            {
                var go = new GameObject("Fruit Tree " + tree.sapling);
                go.transform.SetParent(display, false);
                go.transform.position = map.TileCenter(tree.x, tree.y);
                actor = go.AddComponent<FruitTreeActor>();
                actors[tile] = actor;
                actor.Show(map, tree, false);
            }
            else actor.Show(map, tree, true);
        }
        foreach (var tile in actors.Keys.Where(tile => !seen.Contains(tile)).ToList())
        {
            if (actors[tile] != null) actors[tile].Remove();
            actors.Remove(tile);
        }
        DrawDrops();
    }

    private IEnumerable<OnlineFruitTreeDrop> Drops =>
        (lastSnapshot?.fruitTreeDrops ?? Array.Empty<OnlineFruitTreeDrop>()).Where(drop => drop.location == map.LocationName);

    /// <summary>
    /// Debris on the ground by a tree (what the bag could not take): one icon per item, up to five per
    /// stack, scattered around the tile the way Debris lands.
    /// </summary>
    private void DrawDrops()
    {
        var drops = Drops.ToList();
        string state = string.Join(";", drops.Select(drop => $"{drop.x},{drop.y},{drop.itemId},{drop.amount}"));
        if (state == dropsShown && dropsRoot != null) return;
        dropsShown = state;
        if (dropsRoot != null) Destroy(dropsRoot.gameObject);
        dropsRoot = new GameObject("Fruit Tree Drops").transform;
        dropsRoot.SetParent(map.transform, false);
        var online = LocationManager.LocalFarmerComponent<OnlineGameState>();
        if (online == null) return;
        foreach (OnlineFruitTreeDrop drop in drops)
        {
            Sprite icon = online.ResolveItem(drop.itemId)?.GetIcon();
            if (icon == null) continue;
            var random = new System.Random(drop.x * 7919 + drop.y * 31 + drop.itemId.GetHashCode());
            for (int i = 0; i < Mathf.Min(drop.amount, 5); i++)
            {
                var go = new GameObject("Drop " + drop.itemId);
                go.transform.SetParent(dropsRoot, false);
                Vector3 at = map.TileCenter(drop.x, drop.y) +
                             new Vector3((float)random.NextDouble() * 1.6f - 0.8f, -0.55f - (float)random.NextDouble() * 0.5f, 0f);
                go.transform.position = at;
                float size = Mathf.Max(icon.bounds.size.x, icon.bounds.size.y);
                go.transform.localScale = Vector3.one * (size > 0.01f ? 0.75f / size : 1f);
                var renderer = go.AddComponent<SpriteRenderer>();
                renderer.sprite = icon;
                renderer.sortingOrder = WorldSortOrder.GetOrder(at.y);
            }
        }
    }

    /// <summary>Debris.collect: walking up to items on the ground picks them up.</summary>
    private void Update()
    {
        if (map == null || requestPending || Time.time < nextPickupAt || lastSnapshot?.fruitTreeDrops == null) return;
        if (LocationManager.Instance?.CurrentLocation != map) return;
        var farmer = LocationManager.Instance.LocalFarmer;
        var online = farmer != null ? farmer.GetComponent<OnlineGameState>() : null;
        if (online == null) return;
        Vector2 standing = farmer.GetComponent<CharacterMotor>()?.StandingPosition ?? (Vector2)farmer.transform.position;
        OnlineFruitTreeDrop near = Drops.FirstOrDefault(drop =>
            ((Vector2)map.TileCenter(drop.x, drop.y) + Vector2.down * 0.8f - standing).sqrMagnitude <= 1.3f * 1.3f);
        if (near == null) return;
        nextPickupAt = Time.time + 0.75f;
        requestPending = true;
        online.FruitTreeAction("pickup", map.LocationName, near.x, near.y, null, null, error =>
        {
            requestPending = false;
            if (error == null) { GameAudio.Play("coin"); return; }
            nextPickupAt = Time.time + 3f;
            if (Time.time >= nextFullNoticeAt)
            {
                nextFullNoticeAt = Time.time + 6f;
                NpcConversation.ShowNotice(error);
            }
        });
    }

    private static Vector2Int TargetTile(GameLocation map, Vector2? pointer, Vector2 standing, Vector2 facing)
    {
        Vector2 target = pointer ?? standing + (facing.sqrMagnitude > 0.001f ? facing.normalized : Vector2.down);
        Vector3 local = map.transform.InverseTransformPoint(target);
        return new Vector2Int(Mathf.FloorToInt(local.x), -Mathf.FloorToInt(local.y));
    }

    private static bool InReach(GameLocation map, Vector2Int tile, Vector2 standing) =>
        ((Vector2)map.TileCenter(tile.x, tile.y) - standing).sqrMagnitude <= 1.9f * 1.9f;

    internal static FruitTreeActor ActorAt(GameLocation map, Vector2Int tile)
    {
        var view = map != null ? map.GetComponent<FruitTreeView>() : null;
        return view != null && view.actors.TryGetValue(tile, out var actor) && actor != null ? actor : null;
    }

    /// <summary>
    /// A sapling in hand plants it (Object.placementAction); the action button on a tree shakes it
    /// (FruitTree.performUseAction).
    /// </summary>
    internal static bool TryUse(Vector2? pointer, bool interaction, Vector2 standing, Vector2 facing, PlayerInventory inventory)
    {
        GameLocation map = LocationManager.Instance?.CurrentLocation;
        var online = inventory != null ? inventory.GetComponent<OnlineGameState>() : null;
        if (map == null || online?.Snapshot == null || !IsMap(map.LocationName)) return false;
        lastSnapshot = online.Snapshot;
        Vector2Int tile = TargetTile(map, pointer, standing, facing);
        FruitTreeActor actor = ActorAt(map, tile);
        if (actor != null)
        {
            if (!interaction || !InReach(map, tile, standing)) return false;
            actor.UseAction(online, standing);
            return true;
        }
        InventorySlot selected = inventory.SelectedItem;
        string held = selected?.amount > 0 ? selected.itemData?.itemId : null;
        if (held == null || !Saplings.ContainsKey(held)) return false;
        if (!InReach(map, tile, standing)) return false;
        string problem = PlantingProblem(map, tile, selected.itemData?.displayName);
        if (problem != null)
        {
            // Object.placementAction refuses with Game1.showRedMessage.
            if (problem.Length > 0) HudToast.ShowError(problem);
            else GameAudio.Play("cancel");
            return true;
        }
        if (requestPending) return true;
        requestPending = true;
        online.FruitTreeAction("plant", map.LocationName, tile.x, tile.y, held, null, error =>
        {
            requestPending = false;
            if (error != null) { HudToast.ShowError(error); return; }
            GameAudio.Play("dirtyHit");
            if (online != null) online.StartCoroutine(PlayLater("coin", 0.1f));
        });
        return true;
    }

    private static System.Collections.IEnumerator PlayLater(string cue, float seconds)
    {
        yield return new WaitForSeconds(seconds);
        GameAudio.Play(cue);
    }

    internal static bool IsSapling(string itemId) => itemId != null && Saplings.ContainsKey(itemId);
    internal static bool CanPlant(GameLocation map, Vector2Int tile) =>
        IsMap(map.LocationName) && PlantingProblem(map, tile, null) == null;

    /// <summary>
    /// What the client can see of Object.canBePlacedHere / placementAction for a sapling: open
    /// ground, not tilled, no tree within two tiles, nothing on the eight tiles around.
    /// The server checks again with the saved objects, crops and buildings.
    /// </summary>
    private static string PlantingProblem(GameLocation map, Vector2Int tile, string saplingName)
    {
        var cell = new Vector3Int(tile.x, -tile.y, 0);
        Tilemap Layer(string name) => map.transform.Find(name)?.GetComponent<Tilemap>();
        if (Layer("Back")?.HasTile(cell) != true ||
            Layer("MapCollision")?.HasTile(cell) == true || Layer("Buildings")?.HasTile(cell) == true)
            return "";
        if (!LandAreaMap.CanBuild(map, tile.x, tile.y) || LandSlots.IsFarmland(map.LocationName) && FarmRanchView.ReservesCell(tile.x, tile.y)) return "";
        if (Blocked(map, tile, tilledCounts: true)) return "";
        for (int dx = -2; dx <= 2; dx++)
        for (int dy = -2; dy <= 2; dy++)
        {
            var near = new Vector2Int(tile.x + dx, tile.y + dy);
            // Object.cs.13060.
            if (ActorAt(map, near) != null || TreeAt(map, near)) return "Quá gần một cây khác.";
        }
        for (int dx = -1; dx <= 1; dx++)
        for (int dy = -1; dy <= 1; dy++)
            if ((dx != 0 || dy != 0) && Blocked(map, new Vector2Int(tile.x + dx, tile.y + dy), tilledCounts: false))
                // UI:FruitTree_PlacementWarning names the sapling (the wording is ours).
                return $"{(string.IsNullOrEmpty(saplingName) ? "Cây giống" : saplingName)} không thể lớn ở đây: các ô xung quanh phải trống.";
        return null;
    }

    private static bool TreeAt(GameLocation map, Vector2Int tile)
    {
        foreach (Collider2D hit in Physics2D.OverlapBoxAll(map.TileCenter(tile.x, tile.y), new Vector2(0.6f, 0.6f), 0f))
        {
            var tree = hit.GetComponentInParent<FarmTree>();
            if (tree != null && NpcPathfinder.WorldToTile(tree.transform.position) == tile) return true;
        }
        return false;
    }

    // GameLocation.isTileOccupied: objects, stones, twigs, weeds, trees, crops and chests; grass and
    // empty tilled soil (for a neighbour) do not count.
    private static bool Blocked(GameLocation map, Vector2Int tile, bool tilledCounts)
    {
        Transform farmer = LocationManager.Instance?.LocalFarmer?.transform;
        foreach (Collider2D hit in Physics2D.OverlapBoxAll(map.TileCenter(tile.x, tile.y), new Vector2(0.8f, 0.8f), 0f))
        {
            if (farmer != null && hit.transform.IsChildOf(farmer)) continue;
            var plot = hit.GetComponentInParent<CropPlot>();
            if (plot != null)
            {
                if (plot.IsPlanted || tilledCounts && plot.IsTilled) return true;
                continue;
            }
            if (hit.GetComponentInParent<FarmGrass>() != null) continue;
            if (hit.GetComponentInParent<WorldResource>() != null) return true;
            if (hit.isTrigger || hit is TilemapCollider2D || hit is CompositeCollider2D) continue;
            if (hit.GetComponentInParent<CharacterMotor>() != null) continue;
            return true;
        }
        return false;
    }

    internal static void Send(OnlineGameState online, string action, OnlineFruitTree tree, string tool,
        Action<bool> done)
    {
        if (requestPending || online == null) { done(false); return; }
        requestPending = true;
        var before = Counts(online.Snapshot);
        online.FruitTreeAction(action, tree.location, tree.x, tree.y, null, tool, error =>
        {
            requestPending = false;
            if (error != null) NpcConversation.ShowNotice(error);
            done(error == null);
            if (error != null) return;
            // What the server put in the bag flies there from the tree (already granted).
            var after = Counts(online.Snapshot);
            GameLocation map = LocationManager.Instance?.CurrentLocation;
            if (map == null) return;
            Vector3 at = map.TileCenter(tree.x, tree.y);
            Vector2 toFarmer = LocationManager.Instance?.LocalFarmer != null
                ? ((Vector2)(LocationManager.Instance.LocalFarmer.transform.position - at)).normalized : Vector2.down;
            foreach (var pair in after)
            {
                int gained = pair.Value - before.GetValueOrDefault(pair.Key);
                if (gained <= 0) continue;
                ItemData item = online.ResolveItem(pair.Key);
                for (int i = 0; i < Mathf.Min(gained, 12); i++)
                {
                    Vector3 from = at + new Vector3(UnityEngine.Random.Range(-1f, 1f),
                        action == "shake" ? UnityEngine.Random.Range(1.5f, 3f) : UnityEngine.Random.Range(0f, 0.5f), 0f);
                    WorldItemDrop.Spawn(item, 1, from, toFarmer + UnityEngine.Random.insideUnitCircle * 0.5f,
                        location: map, alreadyGranted: true);
                }
            }
        });
    }

    private static Dictionary<string, int> Counts(OnlineGameSnapshot snapshot)
    {
        var counts = new Dictionary<string, int>();
        if (snapshot?.inventory == null) return counts;
        foreach (var stack in snapshot.inventory)
            if (stack != null && !string.IsNullOrEmpty(stack.itemId))
                counts[stack.itemId] = counts.GetValueOrDefault(stack.itemId) + stack.amount;
        return counts;
    }
}
