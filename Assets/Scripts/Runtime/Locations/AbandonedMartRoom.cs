using UnityEngine;

/// <summary>
/// AbandonedJojaMart: the last note of the Junimos lies there with a Junimo beside it, from the lightning that opened the
/// door until the missing bundle is done, when the movie theater is on its way.
/// </summary>
internal sealed class AbandonedMartRoom : MonoBehaviour
{
    internal const string Map = "AbandonedJojaMart";
    internal const int Area = 6;
    private static readonly Vector2Int NoteAt = new(8, 8), JunimoAt = new(8, 7);
    private static AbandonedMartRoom active;

    private GameLocation location;
    private MapOverride map;
    private JunimoNoteTile tile;
    private SpriteRenderer note;
    private UnityEngine.Rendering.Universal.Light2D glow;
    private JunimoHelper junimo;
    private float takenAt = -1f;

    private static OnlineGameSnapshot Snapshot => LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>()?.Snapshot;

    internal static Vector2Int? NoteTile =>
        active != null && active.note != null && LocationManager.Instance?.CurrentLocation == active.location ? NoteAt : null;

    internal static void Attach(GameLocation map)
    {
        if (map == null || map.LocationName != Map || map.GetComponent<AbandonedMartRoom>() != null) return;
        map.gameObject.AddComponent<AbandonedMartRoom>().location = map;
    }

    private void OnEnable() => active = this;

    private void OnDisable()
    {
        if (active == this) active = null;
        // Every visit starts anew: the note twinkles again.
        Clear();
    }

    private void OnDestroy() => tile?.Dispose();

    private void Update()
    {
        var milestones = Snapshot?.milestones;
        if (milestones == null) return;
        bool wanted = !milestones.HasSeen("ccMovieTheater");
        if (wanted && note == null) Place();
        if (note == null) return;
        note.sprite = tile.Sprite(CommunityCenterRooms.NoteFrame());
        glow.intensity = WorldLightingController.AmbientDarkness;
        if (wanted || JunimoNoteMenu.IsOpen) return;
        // doRestoreAreaCutscene: a second's pause, and the note is gone after 100 ms.
        if (takenAt < 0f)
        {
            takenAt = Time.unscaledTime;
            StartCoroutine(Pause(LocationManager.Instance.LocalFarmer));
        }
        else if (Time.unscaledTime - takenAt >= 0.1f)
        {
            if (junimo != null) junimo.FadeAway();
            junimo = null;
            Clear();
        }
    }

    /// <summary>freezePause = 1000.</summary>
    private static System.Collections.IEnumerator Pause(CharacterMotor farmer)
    {
        farmer.SetMovement(Vector2.zero);
        farmer.IsMovementEnabled = false;
        yield return new WaitForSecondsRealtime(1f);
        farmer.IsMovementEnabled = true;
    }

    private void Place()
    {
        tile ??= new JunimoNoteTile(MapOverride.Piece("CommunityCenter_Ruins"));
        Sprite first = tile.Sprite(CommunityCenterRooms.NoteFrame());
        if (first == null) return;
        takenAt = -1f;
        var paper = new GameObject("Junimo note");
        paper.transform.SetParent(transform, false);
        paper.transform.position = location.TileCenter(NoteAt.x, NoteAt.y);
        note = paper.AddComponent<SpriteRenderer>();
        note.sprite = first;
        note.sortingOrder = WorldSortOrder.GetOrder(paper.transform.position.y - 0.5f);
        glow = JunimoNoteTile.AddLight(paper.transform);
        JunimoNoteTile.Twinkle(location, NoteAt);
        map ??= new MapOverride(location);
        map.BlockWay(NoteAt.x, NoteAt.y);
        map.Refresh();
        junimo = JunimoHelper.Create(location, Area, location.TileCenter(JunimoAt.x, JunimoAt.y));
    }

    private void Clear()
    {
        if (note != null) Destroy(note.gameObject);
        note = null;
        if (junimo != null) Destroy(junimo.gameObject);
        junimo = null;
        map?.TakeBack();
    }
}
