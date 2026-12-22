using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Stable's horse in the world (Characters/Horse.cs, Buildings/Stable.cs): keeps the server's
/// horse, puts it on its map when nobody rides it, answers clicks on it (name, hat, mount) and keeps
/// the farmer's riding in step with the server (the morning brings it back to the stable).
/// Also opens the stable's bottom row, where the horse stands (Stable.intersects).
/// </summary>
internal sealed class HorseWorld : MonoBehaviour
{
    private static HorseWorld instance;
    private static OnlineHorse state;
    private static OnlineGameSnapshot seenSnapshot;
    private static int pending;
    private HorseActor actor;

    internal static OnlineHorse State => state;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (instance != null) return;
        var go = new GameObject("HorseWorld");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<HorseWorld>();
    }

    private static CharacterMotor LocalFarmer => LocationManager.Instance != null ? LocationManager.Instance.LocalFarmer : null;
    private static OnlineGameState Online => LocalFarmer != null ? LocalFarmer.GetComponent<OnlineGameState>() : null;

    private static HorseRider RiderOf(CharacterMotor motor)
    {
        if (motor == null) return null;
        var rider = motor.GetComponent<HorseRider>();
        return rider != null ? rider : motor.gameObject.AddComponent<HorseRider>();
    }

    private void Update()
    {
        var manager = LocationManager.Instance;
        CharacterMotor motor = LocalFarmer;
        if (manager == null || motor == null)
        {
            RemoveActor();
            return;
        }
        HorseRider rider = RiderOf(motor);
        OnlineGameSnapshot snapshot = motor.GetComponent<OnlineGameState>()?.Snapshot;
        if (snapshot != null && snapshot != seenSnapshot && pending == 0)
        {
            seenSnapshot = snapshot;
            Adopt(snapshot.horse, rider, manager);
        }
        UpdateActor(manager.CurrentLocation, rider);
    }

    /// <summary>Takes the server's horse; the farmer's riding follows it unless they are mid-jump.</summary>
    private static void Adopt(OnlineHorse server, HorseRider rider, LocationManager manager)
    {
        state = server != null && server.exists ? Copy(server) : null;
        if (rider.Busy) return;
        if (state == null)
        {
            // Stable.performActionOnDemolition: demolishStableEvent gets the rider off.
            if (rider.Mounted) rider.Unmount();
            return;
        }
        if (rider.Mounted && !state.ridden) rider.Unmount();
        else if (!rider.Mounted && state.ridden)
        {
            GameLocation here = manager.CurrentLocation;
            if (here != null && here.IsOutdoors && !manager.IsWarping)
            {
                // Loaded while riding: the horse is still under the farmer.
                rider.Hat = state.hat;
                rider.SetMounted(true);
            }
            else
            {
                // Riding can't go on indoors: the horse waits where it was last left.
                var horse = state;
                horse.ridden = false;
                Send((online, done) => online.DismountHorse(horse.location, horse.x, horse.y, horse.facing, done), null);
            }
        }
        if (rider.Mounted) rider.Hat = state.hat;
    }

    private static OnlineHorse Copy(OnlineHorse horse) => new()
    {
        exists = horse.exists, ridden = horse.ridden, stableId = horse.stableId, name = horse.name ?? "",
        location = horse.location, hat = string.IsNullOrEmpty(horse.hat) ? null : horse.hat,
        x = horse.x, y = horse.y, facing = horse.facing
    };

    private static void Send(Action<OnlineGameState, Action<string>> request, Action<string> done)
    {
        OnlineGameState online = Online;
        if (online == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        pending++;
        request(online, error =>
        {
            pending = Mathf.Max(0, pending - 1);
            // Read the server's horse again once nothing is on its way.
            if (pending == 0) seenSnapshot = null;
            done?.Invoke(error);
        });
    }

    private void UpdateActor(GameLocation map, HorseRider rider)
    {
        bool show = state != null && !state.ridden && !rider.Mounted && map != null &&
                    string.Equals(map.LocationName, state.location, StringComparison.Ordinal);
        if (!show)
        {
            RemoveActor();
            return;
        }
        if (actor == null || actor.Map != map)
        {
            RemoveActor();
            actor = HorseActor.Create(map);
        }
        actor.Apply(state);
    }

    private void RemoveActor()
    {
        if (actor == null) return;
        actor.gameObject.SetActive(false);
        Destroy(actor.gameObject);
        actor = null;
    }

    private static readonly Dictionary<string, HorseActor> others = new(StringComparer.Ordinal);

    /// <summary>
    /// Other farmers' horses standing on this shared map (a Horse is an NPC of its location, seen by
    /// every farmer there). They stand and fidget, solid like the farmer's own.
    /// </summary>
    internal static void ApplyOthers(StartupApiClient.ParkedHorseDto[] horses, string location)
    {
        GameLocation map = LocationManager.Instance != null ? LocationManager.Instance.CurrentLocation : null;
        var present = new HashSet<string>(StringComparer.Ordinal);
        if (map != null && horses != null)
            foreach (var horse in horses)
            {
                if (horse == null || string.IsNullOrEmpty(horse.ownerId) ||
                    !string.Equals(horse.location, map.LocationName, StringComparison.Ordinal)) continue;
                present.Add(horse.ownerId);
                if (!others.TryGetValue(horse.ownerId, out HorseActor actor) || actor == null || actor.Map != map)
                {
                    if (actor != null) Destroy(actor.gameObject);
                    others[horse.ownerId] = actor = HorseActor.Create(map);
                }
                actor.Apply(new OnlineHorse
                {
                    exists = true, name = horse.name, location = horse.location, x = horse.x, y = horse.y,
                    facing = horse.facing, hat = string.IsNullOrEmpty(horse.hat) ? null : horse.hat
                });
            }
        foreach (string owner in new List<string>(others.Keys))
        {
            if (present.Contains(owner)) continue;
            if (others[owner] != null) Destroy(others[owner].gameObject);
            others.Remove(owner);
        }
    }

    /// <summary>Horse.dismount: the horse stands here now (shown at once, then told to the server).</summary>
    internal static void LeaveHorse(GameLocation map, Vector3 standing, int facing)
    {
        if (map == null) return;
        if (state != null)
        {
            state.ridden = false;
            state.location = map.LocationName;
            state.x = standing.x;
            state.y = standing.y;
            state.facing = facing;
        }
        string location = map.LocationName;
        Send((online, done) => online.DismountHorse(location, standing.x, standing.y, facing, done), error =>
        {
            if (error != null) NpcConversation.ShowNotice(error);
        });
    }

    /// <summary>
    /// Horse.checkAction without a rider: an unnamed horse asks for a name (NamingMenu), a hat in
    /// hand goes on (or takes off) its hat, otherwise the farmer gets on.
    /// </summary>
    internal static bool TryInteract(CharacterMotor motor, Vector2? pointer, PlayerInventory inventory)
    {
        HorseActor horse = instance != null ? instance.actor : null;
        if (horse == null || state == null || motor == null ||
            !horse.Touches(pointer, motor.StandingPosition, motor.Facing)) return false;
        if (pending > 0) return true;
        motor.SetMovement(Vector2.zero);
        if (string.IsNullOrEmpty(state.name))
        {
            AskName();
            return true;
        }
        InventorySlot held = inventory != null ? inventory.SelectedItem : null;
        string heldId = held != null && held.amount > 0 ? held.itemData?.itemId : null;
        if (heldId != null && heldId.StartsWith("hat_", StringComparison.Ordinal))
        {
            bool putting = string.IsNullOrEmpty(state.hat);
            int slot = inventory.SelectedIndex;
            Send((online, done) => online.HatHorse(slot, done), error =>
            {
                if (error != null) { NpcConversation.ShowNotice(error); return; }
                if (putting) GameAudio.Play("dirtyHit");
            });
            return true;
        }
        Vector3 at = horse.transform.position;
        string hat = state.hat;
        HorseRider rider = RiderOf(motor);
        horse.IgnoreFarmer(motor);
        Send((online, done) => online.MountHorse(done), error =>
        {
            if (error != null) { NpcConversation.ShowNotice(error); return; }
            if (state != null) state.ridden = true;
            rider.BeginMount(at, hat);
        });
        return true;
    }

    internal const string HorseFluteId = "object_911";

    /// <summary>
    /// Object.performUseAction for the Horse Flute: Utility.GetHorseWarpRestrictionsForFarmer (a
    /// named horse, outdoors, two clear tiles, nobody riding it), then the tune ("horse_flute",
    /// farmer frames 98-100) and 1.5 s later FarmerTeam.OnRequestHorseWarp: "wand", smoke where the
    /// horse was and where it comes, and a line of sparkles across the farmer's row.
    /// A horse already next to the farmer just stays.
    /// </summary>
    internal static bool TryFlute(CharacterMotor motor, PlayerInventory inventory)
    {
        InventorySlot held = inventory != null ? inventory.SelectedItem : null;
        if (motor == null || held == null || held.amount <= 0 || held.itemData?.itemId != HorseFluteId) return false;
        GameLocation map = LocationManager.Instance != null ? LocationManager.Instance.CurrentLocation : null;
        if (map == null || pending > 0) return true;
        Vector2Int tile = NpcPathfinder.WorldToTile(motor.StandingPosition);
        string refusal = FluteRefusal(map, tile, motor);
        if (refusal != null)
        {
            NpcConversation.ShowNotice(refusal);
            return true;
        }
        if (string.Equals(state.location, map.LocationName, StringComparison.Ordinal))
        {
            Vector2Int horseTile = NpcPathfinder.WorldToTile(new Vector2(state.x, state.y));
            if (Mathf.Abs(horseTile.x - tile.x) <= 1 && Mathf.Abs(horseTile.y - tile.y) <= 1) return true;
        }
        instance.StartCoroutine(PlayFlute(motor, map, tile));
        return true;
    }

    private static string FluteRefusal(GameLocation map, Vector2Int tile, CharacterMotor motor)
    {
        if (state == null || string.IsNullOrEmpty(state.name)) return "Bạn không có ngựa.";
        if (!map.IsOutdoors) return "Không thể gọi ngựa ở đây.";
        var rider = motor.GetComponent<HorseRider>();
        if (state.ridden || rider != null && rider.Mounted) return "Ngựa đang được cưỡi.";
        // isCollidingPosition(tileX * 64, tileY * 64, 128, 64): the farmer's tile and the one to its right.
        Vector3 center = map.TileCenter(tile.x, tile.y) + new Vector3(0.5f, 0f, 0f);
        foreach (Collider2D hit in Physics2D.OverlapBoxAll(center, new Vector2(1.9f, 0.9f), 0f))
            if (!hit.isTrigger && !hit.transform.IsChildOf(motor.transform) &&
                (instance.actor == null || !hit.transform.IsChildOf(instance.actor.transform)))
                return "Không đủ chỗ cho ngựa đến.";
        return null;
    }

    /// <summary>FarmerTeam.OnRequestHorseWarp: eight puffs of smoke (row 10) around a spot.</summary>
    internal static void Smoke(Vector3 at)
    {
        for (int i = 0; i < 8; i++)
            SheetAnimationEffect.Row(at + new Vector3(UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(0f, 1f), 0f), 10);
    }

    /// <summary>FarmerTeam.OnRequestHorseWarp at the farmer: "wand", smoke, and sparkles (row 6) from x + 3 to x - 3, 25 ms apart.</summary>
    internal static void ArrivalEffects(GameLocation map, Vector2Int tile)
    {
        if (map == null) return;
        GameAudio.Play("wand");
        Smoke(map.TileCenter(tile.x, tile.y));
        for (int i = 0; i <= 6; i++)
            SheetAnimationEffect.Row(map.TileCenter(tile.x + 3 - i, tile.y), 6, i * 0.025f);
    }

    private static System.Collections.IEnumerator PlayFlute(CharacterMotor motor, GameLocation map, Vector2Int tile)
    {
        var rider = RiderOf(motor);
        motor.SetMovement(Vector2.zero);
        motor.FaceTowards(Vector2.down);
        motor.IsMovementEnabled = false;
        GameAudio.Play("horse_flute");
        rider.PlayFlute();
        // Others see the tune and the smoke too (the animation and broadcastSprites).
        motor.GetComponent<PlayerAnimationController>()?.Broadcast(FarmerAnimationAction.HorseFlute, null);
        yield return new WaitForSeconds(1.5f);
        motor.IsMovementEnabled = true;
        string refusal = FluteRefusal(map, tile, motor);
        if (refusal != null)
        {
            NpcConversation.ShowNotice(refusal);
            yield break;
        }
        bool wasHere = state != null && string.Equals(state.location, map.LocationName, StringComparison.Ordinal);
        Vector3 from = state != null ? new Vector3(state.x, state.y + 0.25f, 0f) : Vector3.zero;
        string location = map.LocationName;
        Send((online, done) => online.FluteHorse(location, tile.x, tile.y, done), error =>
        {
            if (error != null) { NpcConversation.ShowNotice(error); return; }
            if (wasHere) Smoke(from);
            ArrivalEffects(map, tile);
            if (state != null)
            {
                state.location = location;
                state.x = tile.x + 0.875f;
                state.y = 0.5f - tile.y;
            }
        });
    }

    /// <summary>Horse.nameHorse through the naming box; "newArtifact" when it is named.</summary>
    private static void AskName()
    {
        NpcConversation.ShowTextEntry("Đặt tên cho chú ngựa của bạn", RandomName.Next(), name =>
        {
            name = name?.Trim();
            if (string.IsNullOrEmpty(name)) return;
            Send((online, done) => online.NameHorse(name, done), error =>
            {
                if (error != null) { NpcConversation.ShowNotice(error); return; }
                GameAudio.Play("newArtifact");
            });
        });
    }

    /// <summary>Pixels of animal-door strip under a building's art: none on the Stable's texture.</summary>
    internal static int AnimalDoorStrip(string planName) => planName is "Stable" or "Big Shed" ? 0 : 16;

    /// <summary>Stable.getSourceRectForMenu: the whole texture (it has no animal-door strip), at 4x.</summary>
    internal static bool TryDrawStableInMenu(string kind, Rect box)
    {
        if (kind != "Stable") return false;
        Texture2D art = FarmRanchAssets.Art(FarmRanchAssets.Plan(kind, 1)?.name);
        if (art == null) return false;
        if (Event.current.type != EventType.Repaint) return true;
        float scale = Mathf.Min(4f, box.width / art.width, box.height / art.height);
        var size = new Vector2(art.width, art.height) * scale;
        GUI.DrawTexture(new Rect(box.center - size * 0.5f, size), art);
        return true;
    }

    /// <summary>
    /// Stable.intersects: once built only the top row and the two outer tiles of the bottom row are
    /// solid; the horse stands in the open middle, drawn in front of the stable (its layer is the
    /// top of the bottom row, (tileY + tilesHigh - 1) * 64).
    /// </summary>
    internal static void DecorateStables(GameLocation map, Transform display, IReadOnlyList<OnlineRanchHome> homes)
    {
        if (display == null || homes == null) return;
        foreach (OnlineRanchHome home in homes)
        {
            if (home == null || home.kind != "Stable" || home.level < 1) continue;
            Transform visual = display.Find("RanchBuilding:" + home.id);
            if (visual == null) continue;
            foreach (BoxCollider2D old in visual.GetComponents<BoxCollider2D>())
            {
                old.enabled = false;
                Destroy(old);
            }
            void Solid(float x, float y, float width, float height)
            {
                var box = visual.gameObject.AddComponent<BoxCollider2D>();
                box.size = new Vector2(width, height);
                box.offset = new Vector2(x + width * 0.5f, y + height * 0.5f);
            }
            Solid(0f, 1f, home.width, home.height - 1);
            Solid(0f, 0f, 1f, 1f);
            Solid(home.width - 1f, 0f, 1f, 1f);
            var renderer = visual.GetComponent<SpriteRenderer>();
            if (renderer != null) renderer.sortingOrder = WorldSortOrder.GetOrder(visual.position.y + 1f);
        }
    }
}

/// <summary>The horse standing on a map: its frame, idle fidgets, hat and solid 96 x 32 body.</summary>
internal sealed class HorseActor : MonoBehaviour
{
    private readonly HorseAnimator animator = new();
    private SpriteRenderer body, hat;
    private BoxCollider2D solid;
    private string hatId;
    private int appliedFacing = -1;
    private Collider2D ignored;

    internal GameLocation Map { get; private set; }

    internal static HorseActor Create(GameLocation map)
    {
        var go = new GameObject("Horse");
        go.transform.SetParent(map.transform, false);
        var actor = go.AddComponent<HorseActor>();
        actor.Map = map;
        actor.body = Part(go.transform, "Sprite");
        actor.hat = Part(go.transform, "Hat");
        // An NPC to farmer collisions (farmerPassesThrough false); kinematic, it never walks alone.
        var rigidbody = go.AddComponent<Rigidbody2D>();
        rigidbody.bodyType = RigidbodyType2D.Kinematic;
        rigidbody.useFullKinematicContacts = false;
        actor.solid = go.AddComponent<BoxCollider2D>();
        actor.solid.size = new Vector2(1.5f, 0.5f);
        return actor;
    }

    private static SpriteRenderer Part(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.AddComponent<SpriteRenderer>();
    }

    internal void Apply(OnlineHorse horse)
    {
        var position = new Vector3(horse.x, horse.y, 0f);
        if ((transform.position - position).sqrMagnitude > 0.0001f) transform.position = position;
        if (appliedFacing != horse.facing)
        {
            appliedFacing = horse.facing;
            animator.Face(Mathf.Clamp(horse.facing, 0, 3));
        }
        hatId = horse.hat;
    }

    /// <summary>The farmer stepping onto (or off) the horse passes through it until they are apart.</summary>
    internal void IgnoreFarmer(CharacterMotor motor)
    {
        var farmer = motor != null ? motor.GetComponent<Collider2D>() : null;
        if (farmer == null || solid == null) return;
        Physics2D.IgnoreCollision(solid, farmer, true);
        ignored = farmer;
    }

    private void Update()
    {
        animator.MaybeFidget(Time.deltaTime);
        animator.Tick(Time.deltaTime);
        body.sprite = HorseArt.Frame(animator.Frame);
        body.flipX = animator.Flip;
        body.transform.localPosition = HorseArt.BodyOffset(animator.Flip);
        body.sortingOrder = WorldSortOrder.GetOrder(transform.position.y);
        bool shown = HorseArt.HatPlacement(animator.Frame, animator.Flip, animator.Facing, hatId, 0f,
            out Vector3 hatAt, out int direction);
        Sprite hatSprite = shown ? HorseArt.Hat(hatId, direction) : null;
        hat.enabled = hatSprite != null;
        if (hatSprite != null)
        {
            hat.sprite = hatSprite;
            hat.transform.localPosition = hatAt;
            hat.sortingOrder = body.sortingOrder + 1;
        }
        KeepFarmerApart();
    }

    // Horse.dismount: TemporaryPassableTiles lets the farmer walk off a horse they overlap.
    private void KeepFarmerApart()
    {
        CharacterMotor motor = LocationManager.Instance != null ? LocationManager.Instance.LocalFarmer : null;
        var farmer = motor != null ? motor.GetComponent<Collider2D>() : null;
        if (farmer == null || solid == null) return;
        bool overlapping = farmer.enabled && solid.Distance(farmer).isOverlapped;
        if (overlapping && ignored == null)
        {
            Physics2D.IgnoreCollision(solid, farmer, true);
            ignored = farmer;
        }
        else if (!overlapping && ignored != null)
        {
            if (ignored != null && ignored != farmer) Physics2D.IgnoreCollision(solid, ignored, false);
            Physics2D.IgnoreCollision(solid, farmer, false);
            ignored = null;
        }
    }

    /// <summary>
    /// Whether the farmer's click (or, without a pointer, the spot just ahead of them) is on the
    /// horse within reach: its 96 x 32 box, and the sprite that stands about 1.75 tiles above it.
    /// </summary>
    internal bool Touches(Vector2? pointer, Vector2 farmerStanding, Vector2 facing)
    {
        Vector2 feet = transform.position;
        if ((feet - farmerStanding).sqrMagnitude > 2.4f * 2.4f) return false;
        var area = new Rect(feet.x - 0.875f, feet.y - 0.3f, 1.75f, 2.05f);
        if (pointer.HasValue) return area.Contains(pointer.Value);
        var box = new Rect(feet.x - 0.75f, feet.y - 0.3f, 1.5f, 0.6f);
        return box.Contains(farmerStanding + facing.normalized * 0.7f);
    }
}
