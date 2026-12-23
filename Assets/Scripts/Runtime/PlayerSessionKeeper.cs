using System.Collections;
using UnityEngine;

/// <summary>
/// Saves where the player is (map, position, clock, energy, health) whenever they leave the
/// game and resumes it on the next login of the same server day, instead of waking the
/// player in bed.
/// </summary>
internal sealed class PlayerSessionKeeper : MonoBehaviour
{
    private const float AutosaveSeconds = 30f;
    private const float QuitTimeoutSeconds = 3f;

    internal static PlayerSessionKeeper Active { get; private set; }
    /// <summary>This start of the game: the day's clock does not count the time between two of them.</summary>
    internal static System.Guid Run { get; private set; } = System.Guid.NewGuid();
    /// <summary>A smaller difference to the server's clock is only the way there and back.</summary>
    private const long DriftMs = 1000;

    private StartupApiClient api;
    private OnlineGameState online;
    private CharacterMotor motor;
    private NetworkCharacterStats stats;
    private bool resumeOnLoad;
    private bool ready;
    private bool saving;
    private bool quitSaved;
    private float nextAutosave;
    private OnlinePlayerSession lastSafe;

    private OnlinePlayerSession hiddenResume;

    internal void Initialize(StartupApiClient client, bool resume)
    {
        api = client;
        Run = System.Guid.NewGuid();
        // The day waits until the farmer stands in it.
        if (FarmDayClock.Instance != null) FarmDayClock.Instance.IsLoading = true;
        resumeOnLoad = resume;
        online = GetComponent<OnlineGameState>();
        stats = GetComponent<NetworkCharacterStats>();
        OnlinePlayerSession saved = online?.SavedSession;
        if (!resume || saved == null || online.Snapshot == null || !saved.IsFor(online.Snapshot.gameDay)) return;

        // The session is already known on the first frame: show the saved time right away, keep
        // the clock still and the screen black until the farmer stands on the saved spot.
        hiddenResume = saved;
        FarmDayClock clock = FarmDayClock.Instance;
        clock?.RestoreDayMs(saved.dayMs);
        if (clock != null) clock.IsCutscenePaused = true;
        stats?.RestoreVitals(saved.stamina, saved.health, saved.exhausted);
        LocationManager.Instance?.SetCutsceneFade(1f);
    }

    private void Awake()
    {
        // Another farmer's puppet is a copy of the local farmer, with this too until it is removed (RemotePlayerPuppet).
        if (Active == null) Active = this;
        Application.wantsToQuit += OnWantsToQuit;
    }

    private void OnDestroy()
    {
        Application.wantsToQuit -= OnWantsToQuit;
        if (Active != this) return;
        Active = null;
        if (!ready && FarmDayClock.Instance != null) FarmDayClock.Instance.IsLoading = false;
    }

    private IEnumerator Start()
    {
        online ??= GetComponent<OnlineGameState>();
        motor = GetComponent<CharacterMotor>();
        stats ??= GetComponent<NetworkCharacterStats>();
        yield return new WaitUntil(() => online != null && online.Snapshot != null &&
            LocationManager.Instance?.CurrentLocation != null && !StartupSession.IsOpening);
        if (hiddenResume != null)
        {
            yield return Resume(hiddenResume, hidden: true);
            if (FarmDayClock.Instance != null) FarmDayClock.Instance.IsCutscenePaused = false;
            GameLoadingScreen.Hide();
            yield return LocationManager.Instance.RevealOpening();
            // WarpForOpening leaves movement off for its caller (as StartupFarmArrival restores
            // it); without this the farmer stays frozen until some action re-enables it.
            if (motor != null) motor.IsMovementEnabled = true;
        }
        else
        {
            GameLoadingScreen.Hide();
            // Without a snapshot from the menu the session arrives a moment later.
            OnlinePlayerSession saved = online.SavedSession;
            if (resumeOnLoad && saved != null && saved.IsFor(online.Snapshot.gameDay))
                yield return Resume(saved, hidden: false);
        }
        ready = true;
        if (FarmDayClock.Instance != null) FarmDayClock.Instance.IsLoading = false;
        // At once: the server counts this start's time from here.
        nextAutosave = 0f;
    }

    private IEnumerator Resume(OnlinePlayerSession saved, bool hidden)
    {
        var locations = LocationManager.Instance;
        Vector2 facing = new Vector2(saved.facingX, saved.facingY);
        if (facing.sqrMagnitude < 0.01f) facing = Vector2.down;
        int tileX = Mathf.FloorToInt(saved.x);
        int tileY = -Mathf.FloorToInt(saved.y);

        if (locations.CurrentLocation.LocationName != saved.location)
        {
            // While hidden, warp without the usual fade so the start map never flashes.
            if (hidden) yield return locations.WarpForOpening(saved.location, new Vector2Int(tileX, tileY));
            else
            {
                locations.WarpFarmer(saved.location, tileX, tileY, facing);
                yield return null;
                yield return new WaitUntil(() => !locations.IsWarping);
            }
        }

        GameLocation here = locations.CurrentLocation;
        if (here != null && here.LocationName == saved.location && motor != null)
        {
            // WarpFarmer snaps to the map entry (FarmHouse always uses its door), so place
            // the standing collider back on the saved spot when it is still clear.
            var desired = new Vector3(saved.x, saved.y, 0f);
            if (locations.TryGetCutsceneStandingPosition(here, desired, out Vector3 standing))
            {
                Vector3 pivot = standing - (motor.StandingPosition - motor.transform.position);
                motor.transform.position = pivot;
                if (motor.body != null)
                {
                    motor.body.position = pivot;
                    motor.body.linearVelocity = Vector2.zero;
                }
                Physics2D.SyncTransforms();
            }
            motor.FaceTowards(facing);
        }

        FarmDayClock.Instance?.RestoreDayMs(saved.dayMs);
        stats?.RestoreVitals(saved.stamina, saved.health, saved.exhausted);
        stats?.RestoreRested(saved.day, saved.restEnergy);
        GameAudio.RefreshLocationMusic();
    }

    private void Update()
    {
        if (!ready) return;
        OnlinePlayerSession current = Capture();
        if (current != null) lastSafe = current;
        else if (lastSafe != null && online?.Snapshot != null && lastSafe.day < online.Snapshot.gameDay && stats != null)
        {
            // The new day is settled but the farmer is still in the night's screens: keep the morning's energy
            // (half after exhaustion, less after a late night), so leaving now does not give a full bar.
            lastSafe = Morning();
            nextAutosave = 0f;
        }
        // A scene or a warp: the place waits, the clock does not.
        else if (lastSafe != null && FarmDayClock.Instance is { IsClockStopped: false } clock && lastSafe.day == clock.Day)
            StampClock(lastSafe, clock);
        if (Time.unscaledTime < nextAutosave || saving || lastSafe == null) return;
        nextAutosave = Time.unscaledTime + AutosaveSeconds;
        StartCoroutine(SaveRoutine(lastSafe));
    }

    private IEnumerator SaveRoutine(OnlinePlayerSession session)
    {
        saving = true;
        long claimed = session.dayMs;
        int day = session.day;
        yield return api.SaveSession(session, (saved, error) =>
        {
            if (error != null) Debug.LogWarning("Could not save the play session: " + error);
            var clock = FarmDayClock.Instance;
            if (saved == null || clock == null || clock.IsClockStopped || clock.Day != day) return;
            long drift = saved.dayMs - claimed;
            if (drift > DriftMs || drift < -DriftMs) clock.Correct(drift);
        });
        saving = false;
    }

    /// <summary>Current state, or null while it must not be saved (night, warps, cutscenes).</summary>
    private OnlinePlayerSession Capture()
    {
        var clock = FarmDayClock.Instance;
        var locations = LocationManager.Instance;
        GameLocation here = locations?.CurrentLocation;
        if (online?.Snapshot == null || clock == null || here == null || motor == null ||
            StartupSession.IsOpening || clock.IsClockStopped || clock.Day != online.Snapshot.gameDay || clock.IsCutscenePaused || locations.IsWarping)
            return null;
        string name = here.LocationName;
        // Mine floors and temporary festival maps are rebuilt on entry; keep the last
        // ordinary map instead (time and energy still come from the newest capture).
        if (string.IsNullOrEmpty(name) || MineManager.IsMineFloor(name) || name.Contains("-"))
        {
            if (lastSafe == null) return null;
            StampClock(lastSafe, clock);
            lastSafe.stamina = stats != null ? Mathf.Max(-16, Mathf.FloorToInt(stats.ExactStamina)) : lastSafe.stamina;
            lastSafe.health = stats != null ? stats.Health : lastSafe.health;
            lastSafe.exhausted = stats != null && stats.IsExhausted;
            return lastSafe;
        }
        Vector3 standing = motor.StandingPosition;
        var session = new OnlinePlayerSession
        {
            day = online.Snapshot.gameDay,
            location = name,
            x = standing.x,
            y = standing.y,
            facingX = motor.Facing.x,
            facingY = motor.Facing.y,
            stamina = stats != null ? Mathf.Max(-16, Mathf.FloorToInt(stats.ExactStamina)) : 270,
            health = stats != null ? stats.Health : 100,
            exhausted = stats != null && stats.IsExhausted
        };
        StampClock(session, clock);
        return session;
    }

    private void StampClock(OnlinePlayerSession session, FarmDayClock clock)
    {
        session.time = clock.TimeOfDay;
        session.dayMs = clock.DayMs;
        session.run = Run.ToString();
        session.restEnergy = stats != null ? stats.RestedOn(clock.Day) : 0;
    }

    /// <summary>Waking at 6:00 on the new day, where the farmer lies in the farmhouse.</summary>
    private OnlinePlayerSession Morning()
    {
        Vector3 standing = motor != null ? motor.StandingPosition : Vector3.zero;
        return new OnlinePlayerSession
        {
            day = online.Snapshot.gameDay, location = "FarmHouse", x = standing.x, y = standing.y, facingY = -1f,
            time = 600, run = Run.ToString(), stamina = Mathf.FloorToInt(stats.ExactStamina), health = stats.Health
        };
    }

    /// <summary>Saves synchronously; used right before leaving the GamePlay scene.</summary>
    internal void SaveNow()
    {
        if (!ready || quitSaved) return;
        OnlinePlayerSession session = Capture() ?? lastSafe;
        if (session == null) return;
        quitSaved = api.SaveSessionBlocking(session, QuitTimeoutSeconds);
    }

    private bool OnWantsToQuit()
    {
        if (quitSaved || !ready) return true;
        SaveNow();
        quitSaved = true;
        return true;
    }

    // In the editor, stopping Play mode skips wantsToQuit.
    private void OnApplicationQuit() => SaveNow();
}
