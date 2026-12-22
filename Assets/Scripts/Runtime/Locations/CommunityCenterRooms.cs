using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Per-room restoration of the ruined Community Center (CommunityCenter.loadArea): a finished
/// room copies its tiles from CommunityCenter_Refurbished. Rooms finished earlier are restored
/// on arrival; a room finished while the farmer is here (at its note or from the admin panel) plays
/// restoreAreaCutscene first: Junimos pop in all over the room, the screen glows white with the
/// area-completion message, the room is rebuilt, and its Junimo carries a star to the plaque. After
/// the last room the six Junimos dance goodbye and the hut leaves (Junimo.finalCutscene). The
/// Junimos of the notes, the notes themselves and the chest of forgotten rewards are here too; the
/// refurbished map only has its stars and that chest.
/// </summary>
internal sealed class CommunityCenterRooms : MonoBehaviour
{
    internal const string RefurbishedMap = "CommunityCenter_Refurbished", JojaMap = "CommunityCenter_Joja";
    private static readonly string[] Layers = { "Back", "Buildings", "Front", "Front2", "MapCollision" };
    private static readonly string[] RoomIds = { "pantry", "crafts", "fish", "boiler", "vault", "bulletin" };

    // CommunityCenter.getAreaBounds, in map tiles.
    private static readonly RectInt[] AreaBounds =
    {
        new(0, 0, 22, 11), new(0, 12, 21, 17), new(35, 4, 9, 9),
        new(52, 9, 16, 12), new(45, 0, 15, 9), new(22, 13, 28, 9)
    };

    // CommunityCenter.getNotePosition: the Junimo note (bundle "book") left in each room.
    private static readonly Vector2Int[] NotePositions =
        { new(14, 5), new(14, 23), new(40, 10), new(63, 14), new(55, 6), new(46, 11) };
    private const int BulletinArea = 5;

    // CommunityCenter.getJunimoNoteTileFrames: townInterior tile indices, 70 ms per frame.
    private static readonly int[] NoteFrames =
        { 1833, 1833, 1833, 1833, 1833, 1833, 1833, 1833, 1833, 1832,
          1824, 1825, 1826, 1827, 1828, 1829, 1830, 1831, 1832, 1833 };
    private static readonly int[] BulletinFrames =
        { 1741, 1741, 1741, 1741, 1741, 1741, 1741, 1741, 1741, 1773, 1805, 1805, 1773 };
    private const string NoteSheetPrefix = "townInterior_";

    // CommunityCenter.getAreaBounds 7 (rebuilt with the bulletin board) and 8 (the Junimo hut,
    // replaced after the goodbye), stored after the six rooms in the refurbished tile copy.
    private static readonly RectInt[] ExtraBounds = { new(44, 10, 6, 3), new(22, 4, 13, 9) };
    private const int BulletinExtra = 0, HutExtra = 1;

    // CommunityCenter.draw: plaque stars, top-left in world pixels at 4x.
    private static readonly Vector2[] StarPixels =
        { new(2136, 324), new(2136, 364), new(2096, 384), new(2056, 364), new(2056, 324), new(2096, 308) };
    private static readonly Vector2Int HutDoor = new(25, 10), PlaqueSpot = new(32, 9);
    // CommunityCenter.missedRewardsChestTile, and the tile of townInterior_2 that shows it.
    private static readonly Vector2Int ChestTile = new(22, 10);
    private const string ChestSheetPrefix = "townInterior_2_";
    private const int ChestIndex = 5;
    internal const int MissedRewards = -1;
    // Strings\Locations:CommunityCenter_AreaCompletion1-6, by the number of rooms restored.
    private static readonly string[] CompletionMessages =
    {
        "Cảm ơn bạn. Chúng tôi sẽ không quên lòng tốt này.",
        "Sức sống đang dần quay lại nơi này...",
        "Một nửa căn nhà đã hồi sinh. Các Junimo vui lắm!",
        "Rừng và thị trấn lại gần nhau thêm một chút.",
        "Chỉ còn một phòng nữa thôi!",
        "Nhà văn hóa đã hồi sinh trọn vẹn. Cảm ơn bạn!"
    };
    private static readonly string[] GoodbyeLines = { "Tạm biệt!", "Cảm ơn bạn!" };
    // Written in the Junimos' own signs, which only stand for English letters.
    private static readonly string[] StarLines = { "Thank you!", "We are happy!" };
    private static readonly string[] BundleLines = { "Thank you!", "Thanks for the gift!" };
    private static readonly Color TextColor = new Color32(34, 17, 34, 255);
    private const float Frame = 1f / 60f;
    private const float GlowPerSecond = 0.005f * 60f;
    private const float TilesPerPixelFrame = 60f / 64f;

    private readonly Queue<int> pending = new();
    private readonly HashSet<Vector2Int> occupied = new();
    private readonly HashSet<int> awaitingStar = new();
    private readonly SpriteRenderer[] stars = new SpriteRenderer[6];
    /// <summary>getJunimoForArea.</summary>
    private readonly Dictionary<int, JunimoHelper> helpers = new();
    private readonly Dictionary<int, int> lastBundleColor = new();
    private readonly Queue<(int Area, int Color)> finished = new();
    private SpriteRenderer chest;
    private bool chestBlocks, arrived, panning;
    private readonly bool[] extraApplied = new bool[2];
    private bool playing, whole;
    private string message;
    private float messageAlpha, nextMeep, nextWhip;

    private struct CellCopy
    {
        public Vector3Int Cell;
        public TileBase Tile;
        public Matrix4x4 Matrix;
        public Color Color;
        public TileFlags Flags;
    }

    // layer -> area -> cells of the refurbished map, read once per session.
    private static Dictionary<string, List<CellCopy>[]> refurbished;
    private static CommunityCenterRooms active;

    private GameLocation location;
    private readonly bool[] applied = new bool[AreaBounds.Length];
    private readonly HashSet<int> celebrating = new();
    private readonly List<JunimoHelper> crowd = new();
    private readonly SpriteRenderer[] notes = new SpriteRenderer[AreaBounds.Length];
    private readonly bool[] noteBlocks = new bool[AreaBounds.Length];
    private readonly UnityEngine.Rendering.Universal.Light2D[] noteLights = new UnityEngine.Rendering.Universal.Light2D[AreaBounds.Length];
    private JunimoNoteTile noteTile, chestTile;

    internal static bool IsCelebrating => active != null && (active.celebrating.Count > 0 || active.panning);
    /// <summary>
    /// No story event starts over a restore cutscene, nor during the visit a room was restored in:
    /// the opening ceremony waits until the farmer comes back in.
    /// </summary>
    internal static bool HoldsEvents => active != null &&
        LocationManager.Instance?.CurrentLocation == active.location && (IsCelebrating || active.restoredThisVisit);
    private bool restoredThisVisit;

    /// <summary>
    /// Tiles that open a room's bundles: each visible note (the bulletin board also by its board tile); and the chest
    /// of forgotten rewards, as area <see cref="MissedRewards"/>.
    /// </summary>
    internal static IEnumerable<(int Area, int X, int Y)> NoteTiles()
    {
        if (AbandonedMartRoom.NoteTile is { } last) yield return (AbandonedMartRoom.Area, last.x, last.y);
        if (active == null || LocationManager.Instance?.CurrentLocation != active.location) yield break;
        for (int area = 0; area < active.notes.Length; area++)
        {
            if (active.notes[area] == null) continue;
            Vector2Int tile = NotePositions[area];
            yield return (area, tile.x, tile.y);
            if (area == BulletinArea) yield return (area, tile.x, tile.y + 1);
        }
        if (active.chest != null) yield return (MissedRewards, ChestTile.x, ChestTile.y);
    }

    /// <summary>The note's tile of townInterior at this moment.</summary>
    internal static int NoteFrame() => NoteFrames[Mathf.FloorToInt(Time.time * 1000f / 70f) % NoteFrames.Length];

    internal static string GoodbyeLine() => GoodbyeLines[UnityEngine.Random.Range(0, GoodbyeLines.Length)];

    /// <summary>
    /// Junimo.bringBundleBackToHut: the room's Junimo comes for a finished bundle once the note is closed. After the last
    /// one of a room the room itself is restored instead.
    /// </summary>
    internal static void BundleFinished(int area, int color)
    {
        if (active != null && area >= 0 && area < AreaBounds.Length) active.finished.Enqueue((area, color));
    }

    internal static void Attach(GameLocation map)
    {
        if (map == null || map.LocationName != "CommunityCenter" || map.GetComponent<CommunityCenterRooms>() != null)
            return;
        if (map.ContentMapName == JojaMap) return;
        var rooms = map.gameObject.AddComponent<CommunityCenterRooms>();
        rooms.location = map;
        // The refurbished map already has every room; only the ruins are patched.
        rooms.whole = map.transform.Find("Front2") != null || map.ContentMapName == RefurbishedMap;
        if (rooms.whole) return;
        // Read the refurbished tiles now, behind the warp's black screen, not mid-cutscene.
        Refurbished();
    }

    private void OnEnable()
    {
        active = this;
        restoredThisVisit = arrived = false;
    }

    private void OnDisable()
    {
        if (active == this) active = null;
        StopAllCoroutines();
        if (celebrating.Count > 0 || panning) EndCelebration();
        playing = false;
        // cleanupBeforePlayerExit: removeJunimo.
        foreach (var helper in helpers.Values) if (helper != null) Destroy(helper.gameObject);
        helpers.Clear();
        finished.Clear();
        awaitingStar.Clear();
    }

    private void OnDestroy()
    {
        noteTile?.Dispose();
        chestTile?.Dispose();
    }

    private static OnlineGameSnapshot Snapshot =>
        LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>()?.Snapshot;

    private void Update()
    {
        var snapshot = Snapshot;
        if (snapshot == null) return;
        if (!arrived)
        {
            arrived = true;
            Arrive(snapshot);
        }
        UpdateStars();
        if (whole) return;
        // Restoring a room and showing new notes wait until the farmer has closed the note and its rewards.
        bool reading = !IsCelebrating && LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>()?.IsChestInteractionOpen == true;
        if (!reading && LocationManager.Instance?.CurrentLocation == location)
        {
            for (int area = 0; area < AreaBounds.Length; area++)
                if (!applied[area] && !celebrating.Contains(area) && IsRestored(snapshot, area)) Celebrate(area);
            while (finished.Count > 0)
            {
                var (area, color) = finished.Dequeue();
                if (!IsRestored(snapshot, area)) StartCoroutine(BringBundleToHut(area, color));
            }
            if (!playing && !panning && celebrating.Count == 0 && NextNote(snapshot) >= 0) StartCoroutine(ShowNewNotes());
        }
        UpdateNotes(snapshot);
    }

    /// <summary>resetSharedState and MakeMapModifications: rooms, notes and Junimos as they are when the farmer comes in.</summary>
    private void Arrive(OnlineGameSnapshot snapshot)
    {
        for (int area = 0; area < AreaBounds.Length; area++)
        {
            if (whole || IsRestored(snapshot, area))
            {
                if (whole) applied[area] = true;
                else if (!applied[area]) Apply(area, showEffects: false);
            }
            else if (IsNoteWanted(snapshot, area))
            {
                CreateNote(area);
                Helper(area)?.MoveTo(location.TileCenter(NotePositions[area].x, NotePositions[area].y + 2));
            }
        }
        if (!whole && !extraApplied[HutExtra] && Array.TrueForAll(applied, done => done)) ApplyExtra(HutExtra, showEffects: false);
        bool missed = false;
        foreach (var _ in PlacedChestUI.Pending(snapshot.bundles, MissedRewards)) missed = true;
        if (missed == (chest != null)) return;
        ShowChest(missed);
        SpawnPuff(UnityEngine.Random.value < 0.5f ? 5 : 46, location.TileCenter(ChestTile.x, ChestTile.y) + new Vector3(0.25f, -0.25f, 0f));
    }

    private JunimoHelper Helper(int area)
    {
        if (helpers.TryGetValue(area, out var helper) && helper != null) return helper;
        helper = JunimoHelper.Create(location, area, location.TileCenter(NotePositions[area].x, NotePositions[area].y + 2));
        if (helper == null) return null;
        helper.Friendly = applied[area];
        return helpers[area] = helper;
    }

    /// <summary>doShowMissedRewardsChest: a Buildings tile, which blocks the way.</summary>
    private void ShowChest(bool visible)
    {
        var collision = Layer("MapCollision");
        var cell = new Vector3Int(ChestTile.x, -ChestTile.y, 0);
        if (!visible)
        {
            Destroy(chest.gameObject);
            chest = null;
            if (chestBlocks && collision != null)
            {
                collision.SetTile(cell, null);
                RefreshCollision(collision);
            }
            chestBlocks = false;
            return;
        }
        // The refurbished map is painted with that sheet; the ruins may not be.
        chestTile ??= new JunimoNoteTile(whole ? gameObject : MapOverride.Piece(RefurbishedMap), ChestSheetPrefix);
        Sprite picture = chestTile.Sprite(ChestIndex);
        if (picture == null) return;
        var go = new GameObject("Missed rewards");
        go.transform.SetParent(transform, false);
        go.transform.position = location.TileCenter(ChestTile.x, ChestTile.y);
        chest = go.AddComponent<SpriteRenderer>();
        chest.sprite = picture;
        chest.sortingOrder = WorldSortOrder.GetOrder(go.transform.position.y - 0.5f);
        if (collision == null || collision.HasTile(cell) || BlockerTile(collision) is not TileBase block) return;
        collision.SetTile(cell, block);
        RefreshCollision(collision);
        chestBlocks = true;
    }

    /// <summary>getJunimoForArea(area).bringBundleBackToHut.</summary>
    private IEnumerator BringBundleToHut(int area, int color)
    {
        lastBundleColor[area] = color;
        var helper = Helper(area);
        var farmer = LocationManager.Instance?.LocalFarmer;
        if (helper == null || farmer == null || helper.IsCarrying) yield break;
        helper.MoveTo(OpenTileNear(NpcPathfinder.WorldToTile(farmer.StandingPosition)));
        if (UnityEngine.Random.value < 0.25f)
            helper.Say(BundleLines[UnityEngine.Random.Range(0, BundleLines.Length)], delayMs: UnityEngine.Random.Range(3000, 6000));
        helper.FadeBack();
        helper.Hold(JunimoHelper.BundleSource, JunimoNoteMenu.BundleColor(color));
        helper.Speed = 1f;
        yield return helper.WalkTo(HutDoor.x, HutDoor.y);
        if (!helper.IsCarrying || awaitingStar.Contains(area)) yield break;
        helper.Drop();
        GameAudio.Play("Ship");
    }

    // ----- Junimo notes -----

    private bool IsNoteWanted(OnlineGameSnapshot snapshot, int area) => !applied[area] &&
        snapshot.milestones?.HasReceived("JojaMember") != true && snapshot.bundles?.Area(area) is { noteVisible: true };

    private int NextNote(OnlineGameSnapshot snapshot)
    {
        for (int area = 0; area < notes.Length; area++)
            if (notes[area] == null && IsNoteWanted(snapshot, area)) return area;
        return -1;
    }

    /// <summary>
    /// setViewportToNextJunimoNoteTarget: the view goes to each new note at 5 pixels a tick, the note appears and is shown
    /// for two seconds; then the screen fades out and back in on the farmer.
    /// </summary>
    private IEnumerator ShowNewNotes()
    {
        panning = true;
        var locations = LocationManager.Instance;
        var farmer = locations.LocalFarmer;
        Hold(farmer);
        var view = new GameObject("Note camera").transform;
        view.SetParent(transform, false);
        view.position = farmer != null ? farmer.StandingPosition : location.TileCenter(HutDoor.x, HutDoor.y);
        locations.SetCutsceneCameraTarget(view);
        for (int area; Snapshot is { } snapshot && (area = NextNote(snapshot)) >= 0; )
        {
            // The original aims at the note tile's corner.
            Vector3 target = location.TileCenter(NotePositions[area].x, NotePositions[area].y) + new Vector3(-0.5f, 0.5f, 0f);
            yield return Pan(view, target, 5f);
            CreateNote(area);
            if (notes[area] == null) break;
            GameAudio.Play("reward");
            yield return Wait(2f);
        }
        yield return Fade(0f, 1f, 0.02f);
        locations.SetCutsceneCameraTarget(null);
        Destroy(view.gameObject);
        panning = false;
        Release(farmer);
        yield return Fade(1f, 0f, 0.02f);
    }

    private static void Hold(CharacterMotor farmer)
    {
        if (FarmDayClock.Instance != null) FarmDayClock.Instance.IsCutscenePaused = true;
        if (farmer == null) return;
        farmer.SetMovement(Vector2.zero);
        farmer.IsMovementEnabled = false;
    }

    private static void Release(CharacterMotor farmer)
    {
        if (FarmDayClock.Instance != null) FarmDayClock.Instance.IsCutscenePaused = false;
        if (farmer != null) farmer.IsMovementEnabled = true;
    }

    /// <summary>globalFadeToBlack and globalFadeToClear, by <paramref name="perTick"/> a tick.</summary>
    private static IEnumerator Fade(float from, float to, float perTick)
    {
        for (float fade = from; fade != to; )
        {
            fade = Mathf.MoveTowards(fade, to, perTick * 60f * Time.unscaledDeltaTime);
            LocationManager.Instance?.SetCutsceneFade(fade, Color.black);
            yield return null;
        }
    }

    private void UpdateNotes(OnlineGameSnapshot snapshot)
    {
        int frame = Mathf.FloorToInt(Time.time * 1000f / 70f);
        for (int area = 0; area < notes.Length; area++)
        {
            if (notes[area] == null) continue;
            // The note of a finished room hangs there until the room is rebuilt.
            if (!IsNoteWanted(snapshot, area) && (applied[area] || !IsRestored(snapshot, area)))
            {
                RemoveNote(area);
                continue;
            }
            int[] frames = area == BulletinArea ? BulletinFrames : NoteFrames;
            notes[area].sprite = noteTile.Sprite(frames[frame % frames.Length]);
            if (noteLights[area] != null) noteLights[area].intensity = WorldLightingController.AmbientDarkness;
        }
    }

    /// <summary>addJunimoNote: the note, its light and four twinkles over it.</summary>
    private void CreateNote(int area)
    {
        Vector2Int tile = NotePositions[area];
        int[] frames = area == BulletinArea ? BulletinFrames : NoteFrames;
        noteTile ??= new JunimoNoteTile(gameObject);
        Sprite first = noteTile.Sprite(frames[0]);
        if (first == null) return;
        var note = new GameObject("Junimo note " + area);
        note.transform.SetParent(transform, false);
        note.transform.position = location.TileCenter(tile.x, tile.y);
        var renderer = note.AddComponent<SpriteRenderer>();
        renderer.sprite = first;
        // Buildings notes sit on the floor like furniture; the bulletin note hangs on the Front layer.
        renderer.sortingOrder = area == BulletinArea ? WorldSortOrder.LayerFront + 1
            : WorldSortOrder.GetOrder(note.transform.position.y - 0.5f);
        notes[area] = renderer;
        noteLights[area] = JunimoNoteTile.AddLight(note.transform);
        JunimoNoteTile.Twinkle(location, tile);

        // A Buildings tile blocks the farmer; mirror that in the collision layer.
        var collision = Layer("MapCollision");
        var cell = new Vector3Int(tile.x, -tile.y, 0);
        if (area != BulletinArea && collision != null && !collision.HasTile(cell) && BlockerTile(collision) is TileBase block)
        {
            collision.SetTile(cell, block);
            RefreshCollision(collision);
            noteBlocks[area] = true;
        }
    }

    private void RemoveNote(int area)
    {
        if (notes[area] != null) Destroy(notes[area].gameObject);
        notes[area] = null;
        if (!noteBlocks[area]) return;
        noteBlocks[area] = false;
        // A restored room already copied its own collision over this cell.
        if (applied[area]) return;
        var collision = Layer("MapCollision");
        if (collision == null) return;
        Vector2Int tile = NotePositions[area];
        collision.SetTile(new Vector3Int(tile.x, -tile.y, 0), null);
        RefreshCollision(collision);
    }

    private static TileBase BlockerTile(Tilemap collision)
    {
        BoundsInt bounds = collision.cellBounds;
        foreach (var cell in bounds.allPositionsWithin)
            if (collision.GetTile(cell) is TileBase tile) return tile;
        return null;
    }

    private static void RefreshCollision(Tilemap collision)
    {
        collision.GetComponent<TilemapCollider2D>()?.ProcessTilemapChanges();
        collision.GetComponent<CompositeCollider2D>()?.GenerateGeometry();
    }

    private static bool IsRestored(OnlineGameSnapshot snapshot, int area)
    {
        // A room paid for through the Joja form is done, but the Junimos never rebuild it.
        if (snapshot.milestones?.HasSeen("joja_" + RoomIds[area]) == true) return false;
        foreach (var room in snapshot.bundles?.areas ?? Array.Empty<OnlineBundleArea>())
            if (room != null && room.area == area && room.complete) return true;
        foreach (var room in snapshot.milestones?.rooms ?? Array.Empty<OnlineBundleRoom>())
            if (room != null && room.done && room.id == RoomIds[area]) return true;
        return false;
    }

    // ----- Restore cutscene (CommunityCenter.restoreAreaCutscene / UpdateWhenCurrentLocation) -----

    /// <summary>Queues the restore cutscene of a room finished while the farmer is in the ruined Community Center.</summary>
    private void Celebrate(int area)
    {
        if (!celebrating.Add(area)) return;
        restoredThisVisit = true;
        pending.Enqueue(area);
        if (!playing) StartCoroutine(PlayPending());
    }

    private IEnumerator PlayPending()
    {
        playing = true;
        Hold(LocationManager.Instance.LocalFarmer);
        while (pending.Count > 0) yield return RestoreAreaCutscene(pending.Dequeue());
        playing = false;
        EndCelebration();
    }

    private IEnumerator RestoreAreaCutscene(int area)
    {
        var locations = LocationManager.Instance;
        var farmer = locations.LocalFarmer;
        var back = Layer("Back");
        var collision = Layer("MapCollision");
        RectInt bounds = AreaBounds[area];
        int roomsDone = 1;
        foreach (bool done in applied) if (done) roomsDone++;

        // Phase 0: one second of silence (changeMusicTrack "none"), then the farmer faces the room.
        GameAudio.PlayMusic("none");
        yield return Wait(1f);
        Face(farmer, Vector2.down);
        Vector3 stand = farmer != null ? farmer.transform.position : default;

        // Phase 1 (3 s): the farmer jumps and trembles; each frame, a 40% chance of a Junimo popping in somewhere in the room.
        float frameClock = 0f;
        for (float elapsed = 0f; elapsed < 3f; elapsed += Time.unscaledDeltaTime)
        {
            for (frameClock += Time.unscaledDeltaTime; frameClock >= Frame; frameClock -= Frame)
                if (UnityEngine.Random.value < 0.4f) SpawnJunimo(area, bounds, back, collision);
            Tremble(farmer, stand, 1f, elapsed);
            yield return null;
        }

        // Phase 2: screenGlowOnce(white, hold) rises at 0.005 a frame while the wind builds up.
        GameAudio.Play("wind");
        for (float glow = 0f; glow < 1f; )
        {
            glow = Mathf.Min(1f, glow + GlowPerSecond * Time.unscaledDeltaTime);
            locations.SetCutsceneFade(glow, Color.white);
            Tremble(farmer, stand, 2f, 1f);
            yield return null;
        }
        // At full glow the message fades in (0.008 a frame) and the Junimos meep more and more for 5.2 s.
        message = CompletionMessages[Mathf.Clamp(roomsDone, 1, CompletionMessages.Length) - 1];
        messageAlpha = 0f;
        for (float elapsed = 0f; elapsed < 5.2f; elapsed += Time.unscaledDeltaTime)
        {
            messageAlpha = Mathf.Min(1f, messageAlpha + 0.48f * Time.unscaledDeltaTime);
            // (5200 - timer) / 10000 per frame, throttled so overlapping cues stay audible.
            float chance = elapsed / 10f * Time.unscaledDeltaTime / Frame;
            if (UnityEngine.Random.value < chance && Time.unscaledTime >= nextMeep)
            {
                nextMeep = Time.unscaledTime + 0.06f;
                GameAudio.Play(UnityEngine.Random.value < 0.5f ? "dustMeep" : "junimoMeep1");
            }
            Tremble(farmer, stand, 2f, 1f);
            yield return null;
        }

        // Phase 3: the room is rebuilt under the flash.
        message = null;
        messageAlpha = 0f;
        ClearJunimos();
        if (farmer != null) farmer.SetCutscenePose(stand, farmer.Facing, false);
        Apply(area, showEffects: true);
        awaitingStar.Add(area);
        KeepFarmerClear(locations, farmer);
        GameAudio.Play("wand");
        GameAudio.PlayMusic("junimoStarSong");
        GameAudio.Play("woodyHit");
        yield return Flash(locations, 0.6f);

        // restoreAreaTimer 2000: at 1000 the room's Junimo comes back for its star.
        yield return Wait(1f);
        bool allDone = Array.TrueForAll(applied, done => done);
        if (allDone)
        {
            // returnToJunimoHutToFetchFinalStar: the last star goes up at once, then the goodbye.
            awaitingStar.Remove(area);
            yield return GoodbyeCutscene(farmer);
            yield break;
        }
        StartCoroutine(DeliverStar(area));
        yield return Wait(1f);
    }

    /// <summary>Farmer.jump and jitterStrength, in pixels.</summary>
    private static void Tremble(CharacterMotor farmer, Vector3 stand, float strength, float sinceJump)
    {
        if (farmer == null) return;
        float ticks = sinceJump * 60f;
        var shake = new Vector3(UnityEngine.Random.Range(-strength, strength),
            UnityEngine.Random.Range(-strength, strength) + Mathf.Max(0f, 8f * ticks - 0.25f * ticks * ticks), 0f);
        farmer.SetCutscenePose(stand + shake / 64f, farmer.Facing, false);
    }

    /// <summary>
    /// Junimo.returnToJunimoHutToFetchStar: the room's Junimo carries the bundle to the hut (25, 10),
    /// fetches a star, walks it to (32, 9) and throws it up onto the plaque. The farmer can move meanwhile.
    /// </summary>
    private IEnumerator DeliverStar(int area)
    {
        var helper = Helper(area);
        if (helper == null)
        {
            awaitingStar.Remove(area);
            yield break;
        }
        if (!helper.IsCarrying)
        {
            helper.MoveTo(OpenTileNear(NotePositions[area]));
            helper.FadeBack();
        }
        helper.Friendly = true;
        helper.Say(StarLines[UnityEngine.Random.Range(0, StarLines.Length)], delayMs: UnityEngine.Random.Range(3000, 6000));
        GameAudio.Play("junimoMeep1");
        // Its last bundle is the one it brought to the hut before the room was finished.
        helper.Hold(JunimoHelper.BundleSource, JunimoNoteMenu.BundleColor(lastBundleColor.TryGetValue(area, out int color) ? color : LastColor(area)));
        helper.Speed = 3f;
        yield return helper.WalkTo(HutDoor.x, HutDoor.y);
        // junimoReachedHutToFetchStar.
        GameAudio.Play("dwop");
        helper.Hold(JunimoHelper.StarSource, Color.white);
        helper.Speed = 1f;
        yield return helper.WalkTo(PlaqueSpot.x, PlaqueSpot.y);
        // placeStar: the star spins up from a tile above the Junimo (8 frames, 40 ms, 10 loops).
        helper.Drop();
        helper.Speed = 3f;
        GameAudio.Play("tinyWhip");
        var star = WorldSprite.Add(location, JunimoHelper.Frames[0].texture, JunimoHelper.StarSource, new Vector2(PlaqueSpot.x, PlaqueSpot.y - 1) * 64f);
        if (star != null)
        {
            star.FrameMs = 40f;
            star.Frames = 8;
            star.Loops = 10;
            star.Scale = 4f * JunimoHelper.Size;
            star.Motion = new Vector2(0.22f, -2f);
            star.Acceleration = new Vector2(0f, 0.01f);
        }
        yield return Wait(3.2f);
        // performStartDoneSpinning: yoba twice and a flash; the star is now on the plaque.
        GameAudio.Play("yoba");
        awaitingStar.Remove(area);
        UpdateStars();
        if (!playing) yield return Flash(LocationManager.Instance, 0.5f);
    }

    /// <summary>
    /// The goodbye after the last room (Junimo.finalCutscene, CommunityCenter.junimoGoodbyeDance,
    /// startGoodbyeDance, endGoodbyeDance and loadJunimoHut).
    /// </summary>
    private IEnumerator GoodbyeCutscene(CharacterMotor farmer)
    {
        var locations = LocationManager.Instance;
        yield return Fade(0f, 1f, 0.005f);

        // finalCutscene: the farmer stands at (29, 11) facing left; the view goes from there to the hut's front at 2 px a
        // tick while the screen clears, and rests a second.
        PlaceFarmer(locations, farmer, 29, 11, Vector2.left);
        var dancers = new List<JunimoHelper>();
        Vector2Int[] spots = { new(23, 11), new(27, 11), new(24, 12), new(28, 12), new(26, 12), new(25, 11) };
        for (int area = 0; area < spots.Length; area++)
        {
            var dancer = Helper(area);
            if (dancer == null) continue;
            // prepareForJunimoDance.
            dancer.Drop();
            dancer.Hide();
            dancer.Busy = true;
            dancer.MoveTo(location.TileCenter(spots[area].x, spots[area].y));
            dancers.Add(dancer);
        }
        var view = new GameObject("Goodbye camera").transform;
        view.SetParent(transform, false);
        Vector3 home = farmer != null ? farmer.StandingPosition : location.TileCenter(29, 11);
        view.position = home;
        locations.SetCutsceneCameraTarget(view);
        locations.SnapCutsceneCamera();
        var clearing = StartCoroutine(Fade(1f, 0f, 0.005f));
        yield return Pan(view, location.TileCenter(32, 6) + new Vector3(0f, 0.5f, 0f), 2f);
        yield return clearing;
        yield return Wait(1f);

        // junimoGoodbyeDance: they are there, and the view goes back to the farmer.
        Face(farmer, Vector2.left);
        foreach (var dancer in dancers) dancer.Appear();
        yield return Pan(view, home, 2f);
        // startGoodbyeDance, for 5 s; endGoodbyeDance: they fade away, and after 3.6 s loadJunimoHut.
        foreach (var dancer in dancers) dancer.SayingGoodbye = true;
        yield return Wait(5f);
        foreach (var dancer in dancers) dancer.FadeAway();
        yield return Wait(3.6f);
        foreach (var dancer in dancers) if (dancer != null) Destroy(dancer.gameObject);
        helpers.Clear();
        Destroy(view.gameObject);
        locations.SetCutsceneCameraTarget(null);

        ApplyExtra(HutExtra, showEffects: true);
        GameAudio.Play("wand");
        HudToast.Show("Các Junimo đã trở về nhà của mình.");
        yield return Flash(locations, 0.6f);
    }

    private static IEnumerator Pan(Transform view, Vector3 target, float pixelsPerTick)
    {
        while ((view.position - target).sqrMagnitude > 0.0004f)
        {
            view.position = Vector3.MoveTowards(view.position, target, pixelsPerTick * TilesPerPixelFrame * Time.unscaledDeltaTime);
            yield return null;
        }
    }

    /// <summary>Colour of the room's last bundle.</summary>
    private static int LastColor(int area)
    {
        int color = 0;
        foreach (var bundle in Snapshot?.bundles?.Area(area)?.bundles ?? Array.Empty<OnlineBundle>())
            if (bundle != null) color = bundle.color;
        return color;
    }

    /// <summary>Utility.getRandomAdjacentOpenTile around a note, as a world position.</summary>
    private Vector3 OpenTileNear(Vector2Int tile)
    {
        var collision = Layer("MapCollision");
        Vector2Int[] around = { new(0, 1), new(1, 0), new(-1, 0), new(0, -1) };
        int first = UnityEngine.Random.Range(0, around.Length);
        for (int i = 0; i < around.Length; i++)
        {
            Vector2Int cell = tile + around[(first + i) % around.Length];
            if (collision == null || !collision.HasTile(new Vector3Int(cell.x, -cell.y, 0)))
                return location.TileCenter(cell.x, cell.y);
        }
        return location.TileCenter(tile.x, tile.y + 1);
    }

    private IEnumerator Flash(LocationManager locations, float seconds)
    {
        for (float elapsed = 0f; elapsed < seconds; elapsed += Time.unscaledDeltaTime)
        {
            locations?.SetCutsceneFade(1f - elapsed / seconds, Color.white);
            yield return null;
        }
        locations?.SetCutsceneFade(0f);
    }

    private static void Face(CharacterMotor farmer, Vector2 direction)
    {
        if (farmer == null) return;
        farmer.SetCutscenePose(farmer.transform.position, direction, false);
    }

    private void PlaceFarmer(LocationManager locations, CharacterMotor farmer, int x, int y, Vector2 facing)
    {
        if (farmer == null) return;
        Vector3 offset = farmer.StandingPosition - farmer.transform.position;
        Vector3 desired = location.TileCenter(x, y);
        if (!locations.TryGetCutsceneStandingPosition(location, desired, out var standing)) standing = desired;
        farmer.SetCutscenePose(standing - offset, facing, false);
    }

    private static Color WithAlpha(Color color, float alpha) => new(color.r, color.g, color.b, alpha);

    // ----- Plaque stars (CommunityCenter.draw) -----

    private void UpdateStars()
    {
        int count = -awaitingStar.Count;
        foreach (bool done in applied) if (done) count++;
        for (int i = 0; i < stars.Length; i++)
        {
            bool show = i < count;
            if (show && stars[i] == null)
            {
                var star = new GameObject("Plaque star " + i);
                star.transform.SetParent(transform, false);
                Vector2 pixel = StarPixels[i];
                star.transform.position = location.TileCenter(0, 0) +
                    new Vector3(pixel.x / 64f - 0.5f, 0.5f - pixel.y / 64f, 0f);
                stars[i] = star.AddComponent<SpriteRenderer>();
                stars[i].sprite = AtlasSprites.FromTop(StardewUiAtlas.Cursors, new RectInt(354, 401, 7, 7), Vector2.up);
                stars[i].sortingOrder = WorldSortOrder.LayerFront + 1;
            }
            else if (!show && stars[i] != null)
            {
                Destroy(stars[i].gameObject);
                stars[i] = null;
            }
        }
    }

    // ----- Overlay text: the area-completion message -----

    /// <summary>drawAboveAlwaysFrontLayer: a lime Junimo above the quoted message, 640 px wide at 2/3 of the view's height.</summary>
    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(message) || messageAlpha <= 0f) return;
        var camera = Camera.main;
        if (camera == null) return;
        float scale = (camera.WorldToScreenPoint(Vector3.right) - camera.WorldToScreenPoint(Vector3.zero)).x / 64f;
        if (scale <= 0f) return;
        Color previous = GUI.color;
        Matrix4x4 matrix = GUI.matrix;
        GUI.depth = -100;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        float middle = Mathf.Floor(Screen.width / scale / 2f), top = Screen.height / scale * 2f / 3f;
        var frames = JunimoHelper.Frames;
        if (frames != null)
        {
            GUI.color = new Color(0f, 1f, 0f, messageAlpha);
            DrawSprite(new Rect(middle - 64f, top - 112f, 64f, 64f), frames[Mathf.FloorToInt(Time.unscaledTime * 1000f % 800f / 100f)]);
        }
        GUI.color = Color.white;
        GameText.Draw(new Rect(middle - 320f, top, 640f, 300f), "\"" + message + "\"",
            GameText.Face.Dialogue, new Color(TextColor.r, TextColor.g, TextColor.b, messageAlpha * 0.6f), shadow: false);
        GUI.matrix = matrix;
        GUI.color = previous;
    }

    private static void DrawSprite(Rect destination, Sprite sprite)
    {
        if (sprite == null) return;
        Rect source = sprite.textureRect;
        Texture2D texture = sprite.texture;
        GUI.DrawTextureWithTexCoords(destination, texture, new Rect(source.x / texture.width,
            source.y / texture.height, source.width / texture.width, source.height / texture.height));
    }

    private void EndCelebration()
    {
        ClearJunimos();
        celebrating.Clear();
        pending.Clear();
        message = null;
        messageAlpha = 0f;
        var locations = LocationManager.Instance;
        panning = false;
        locations?.SetCutsceneFade(0f);
        locations?.SetCutsceneCameraTarget(null);
        Release(locations?.LocalFarmer);
    }

    private static IEnumerator Wait(float seconds)
    {
        for (float elapsed = 0f; elapsed < seconds; elapsed += Time.unscaledDeltaTime) yield return null;
    }

    /// <summary>
    /// UpdateWhenCurrentLocation phase 1: one random spot a frame; skipped when it collides with a
    /// wall or another Junimo (isCollidingPosition), so the room fills up without stacking.
    /// </summary>
    private void SpawnJunimo(int area, RectInt bounds, Tilemap back, Tilemap collision)
    {
        int x = UnityEngine.Random.Range(bounds.xMin, bounds.xMax);
        int y = UnityEngine.Random.Range(bounds.yMin, bounds.yMax);
        var cell = new Vector3Int(x, -y, 0);
        if (back != null && !back.HasTile(cell) || collision != null && collision.HasTile(cell)) return;
        if (!occupied.Add(new Vector2Int(x, y))) return;
        Vector3 position = location.TileCenter(x, y);
        var junimo = JunimoHelper.Create(location, area, position);
        if (junimo == null) return;
        junimo.BecomeTemporary();
        crowd.Add(junimo);
        // broadcastSprites: animations row 5 (puff) or 46 (sparkle) at position + (16, 16).
        SpawnPuff(UnityEngine.Random.value < 0.5f ? 5 : 46, position + new Vector3(0.25f, -0.25f, 0f));
        if (Time.unscaledTime >= nextWhip)
        {
            nextWhip = Time.unscaledTime + 0.05f;
            GameAudio.Play("tinyWhip");
        }
    }

    /// <summary>TemporaryAnimatedSprite(row, position, White): 8 frames of 64 px, 100 ms each, drawn on top.</summary>
    private void SpawnPuff(int row, Vector3 center)
    {
        Texture2D sheet = Resources.Load<NpcCatalog>("NpcCatalog")?.animationsAtlas;
        if (sheet == null) return;
        var puff = new GameObject("Junimo puff");
        puff.transform.SetParent(transform, false);
        puff.transform.position = center;
        var renderer = puff.AddComponent<SpriteRenderer>();
        renderer.sortingOrder = WorldSortOrder.LayerFront + 20;
        StartCoroutine(PlayPuff(renderer, sheet, row));
    }

    private static IEnumerator PlayPuff(SpriteRenderer renderer, Texture2D sheet, int row)
    {
        for (int frame = 0; frame < 8 && renderer != null; frame++)
        {
            // The sheet is drawn at 1x (64 px = one tile), unlike the 16 px tilesheets.
            renderer.sprite = AtlasSprites.FromTop(sheet, new RectInt(frame * 64, row * 64, 64, 64),
                new Vector2(0.5f, 0.5f), 64f);
            for (float t = 0f; t < 0.1f; t += Time.unscaledDeltaTime) yield return null;
        }
        if (renderer != null) Destroy(renderer.gameObject);
    }

    private void ClearJunimos()
    {
        occupied.Clear();
        foreach (var junimo in crowd) if (junimo != null) Destroy(junimo.gameObject);
        crowd.Clear();
    }

    private void KeepFarmerClear(LocationManager locations, CharacterMotor farmer)
    {
        if (farmer == null) return;
        Physics2D.SyncTransforms();
        Vector3 offset = farmer.StandingPosition - farmer.transform.position;
        if (locations.TryGetCutsceneStandingPosition(location, farmer.StandingPosition, out var standing))
            farmer.SetCutscenePose(standing - offset, farmer.Facing, false);
    }

    private Tilemap Layer(string name) => transform.Find(name)?.GetComponent<Tilemap>();

    private void Apply(int area, bool showEffects)
    {
        applied[area] = true;
        CopyTiles(area);
        if (showEffects) Twinkle(AreaBounds[area]);
        // loadArea(5) also loads area 7, always with its twinkles.
        if (area == BulletinArea) ApplyExtra(BulletinExtra, showEffects: true);
    }

    private void ApplyExtra(int extra, bool showEffects)
    {
        extraApplied[extra] = true;
        CopyTiles(AreaBounds.Length + extra);
        if (showEffects) Twinkle(ExtraBounds[extra]);
    }

    /// <summary>loadArea's showEffects: twinkles over 58% of the tiles that nothing stands on.</summary>
    private void Twinkle(RectInt bounds)
    {
        var buildings = Layer("Buildings");
        for (int x = bounds.xMin; x < bounds.xMax; x++)
            for (int y = bounds.yMin; y < bounds.yMax; y++)
            {
                if (UnityEngine.Random.value >= 0.58f || buildings != null && buildings.HasTile(new Vector3Int(x, -y, 0))) continue;
                var twinkle = WorldSprite.AddRow(location, 6, new Vector2(x, y) * 64f);
                if (twinkle == null) return;
                twinkle.FrameMs = 50f;
                twinkle.Motion = new Vector2(UnityEngine.Random.Range(0, 17) / 10f, 0f);
                twinkle.Acceleration = new Vector2(-0.005f, 0f);
                twinkle.DelayMs = UnityEngine.Random.Range(0, 500);
            }
    }

    private void CopyTiles(int area)
    {
        var source = Refurbished();
        if (source == null) return;
        foreach (string layerName in Layers)
        {
            if (!source.TryGetValue(layerName, out var areas)) continue;
            var target = Layer(layerName) ?? CreateLayer(layerName);
            if (target == null) continue;
            foreach (var copy in areas[area])
            {
                target.SetTile(copy.Cell, copy.Tile);
                if (copy.Tile == null) continue;
                target.SetTileFlags(copy.Cell, TileFlags.None);
                target.SetTransformMatrix(copy.Cell, copy.Matrix);
                target.SetColor(copy.Cell, copy.Color);
                target.SetTileFlags(copy.Cell, copy.Flags);
            }
            if (layerName == "MapCollision")
            {
                target.GetComponent<TilemapCollider2D>()?.ProcessTilemapChanges();
                target.GetComponent<CompositeCollider2D>()?.GenerateGeometry();
            }
        }
    }

    /// <summary>The ruins have no Front2 layer; it is cloned empty from the refurbished map.</summary>
    private Tilemap CreateLayer(string layerName)
    {
        GameObject prefab = LocationManager.Instance?.FindMapPrefab(RefurbishedMap);
        Transform template = prefab != null ? prefab.transform.Find(layerName) : null;
        if (template == null || template.GetComponent<Tilemap>() == null) return null;
        var clone = Instantiate(template.gameObject, transform, false);
        clone.name = layerName;
        var tilemap = clone.GetComponent<Tilemap>();
        tilemap.ClearAllTiles();
        return tilemap;
    }

    private static Dictionary<string, List<CellCopy>[]> Refurbished()
    {
        if (refurbished != null) return refurbished;
        GameObject prefab = LocationManager.Instance?.FindMapPrefab(RefurbishedMap);
        if (prefab == null)
        {
            Debug.LogWarning("[CommunityCenterRooms] Missing " + RefurbishedMap + " prefab.");
            return null;
        }
        // Instantiated under an inactive parent so the map never wakes up; only its tiles are read.
        var holder = new GameObject("Refurbished tiles");
        holder.SetActive(false);
        try
        {
            var copy = Instantiate(prefab, holder.transform, false);
            refurbished = new Dictionary<string, List<CellCopy>[]>(StringComparer.Ordinal);
            foreach (string layerName in Layers)
            {
                var tilemap = copy.transform.Find(layerName)?.GetComponent<Tilemap>();
                if (tilemap == null) continue;
                var areas = new List<CellCopy>[AreaBounds.Length + ExtraBounds.Length];
                for (int area = 0; area < areas.Length; area++)
                {
                    areas[area] = new List<CellCopy>();
                    RectInt bounds = area < AreaBounds.Length ? AreaBounds[area] : ExtraBounds[area - AreaBounds.Length];
                    for (int x = bounds.xMin; x < bounds.xMax; x++)
                        for (int y = bounds.yMin; y < bounds.yMax; y++)
                        {
                            var cell = new Vector3Int(x, -y, 0);
                            TileBase tile = tilemap.GetTile(cell);
                            areas[area].Add(new CellCopy
                            {
                                Cell = cell, Tile = tile,
                                Matrix = tile != null ? tilemap.GetTransformMatrix(cell) : Matrix4x4.identity,
                                Color = tile != null ? tilemap.GetColor(cell) : Color.white,
                                Flags = tile != null ? tilemap.GetTileFlags(cell) : TileFlags.None
                            });
                        }
                }
                refurbished[layerName] = areas;
            }
            return refurbished;
        }
        finally { Destroy(holder); }
    }
}
