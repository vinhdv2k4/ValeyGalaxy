using System;
using System.Collections;
using System.Linq;
using DailyEvents;
using UnityEngine;

/// <summary>
/// Admin shortcuts for testing places that need a date or a repair: every festival of the
/// current year (jump to its day, set its opening time and walk in), and the desert bus (restore
/// the Vault, bring Pam to the bus at 10:00 and put the farmer by the ticket machine).
/// </summary>
internal sealed partial class AdminPanel
{
    private const int VaultArea = 4;

    // Runs once the game has reloaded after a day jump (the panel is a new component by then).
    private static Action pendingAfterReload;

    private void DrawTrips()
    {
        GUILayout.Space(8f);
        GUILayout.Label("Đến lễ hội (năm hiện tại):");
        int year = new FarmDate(Mathf.Max(1, online.Snapshot?.gameDay ?? 1)).Year;
        foreach (var entry in DailyEventAssets.Calendar.Events.Where(e => e.kind == "festival"))
        {
            int day = (year - 1) * FarmDate.DaysPerYear + entry.day;
            var date = new FarmDate(day);
            if (GUILayout.Button($"{entry.title} · {date.Season} {date.DayOfSeason} · {entry.start / 100:00}:{entry.start % 100:00}"))
                GoToFestival(entry, day);
        }

        GUILayout.Space(8f);
        GUILayout.Label("Sa mạc Calico:");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Xe buýt sẵn sàng (sửa Két sắt, Pam 10:00)")) ReadyDesertBus();
        if (GUILayout.Button("Đến thẳng sa mạc"))
        {
            open = false;
            LocationManager.Instance?.WarpFarmer("Desert", 18, 27, Vector2.down);
        }
        GUILayout.EndHorizontal();
    }

    /// <summary>Jumps to the festival's day if needed, then opens it like walking into its map.</summary>
    private void GoToFestival(DailyEventDefinition entry, int day)
    {
        if (online.Snapshot?.gameDay == day)
        {
            open = false;
            EnterFestival(entry);
            return;
        }
        pendingAfterReload = () => EnterFestival(entry);
        RunAndReload("day", new StartupApiClient.AdminBody { day = day }, saveSpotFirst: true, returnsSnapshot: true);
    }

    private static void EnterFestival(DailyEventDefinition entry)
    {
        FarmDayClock.Instance?.RestoreTimeOfDay(entry.start);
        DailyEventPlayer.Active?.RecheckArrival();
        var locations = LocationManager.Instance;
        if (locations?.CurrentLocation?.LocationName != entry.location)
            locations?.WarpFarmer(entry.location, entry.x, entry.y, Vector2.down);
    }

    /// <summary>Restores the Vault if needed, sets 10:00 so Pam has reached the bus, and goes to the ticket machine.</summary>
    private void ReadyDesertBus()
    {
        void GoToBusStop()
        {
            if (FarmDayClock.Instance != null && FarmDayClock.Instance.TimeOfDay < 1000)
                FarmDayClock.Instance.RestoreTimeOfDay(1000);
            open = false;
            LocationManager.Instance?.WarpFarmer("BusStop", 17, 12, Vector2.up);
            message = "Xe buýt đã sẵn sàng. Bấm vào máy bán vé để đi sa mạc.";
        }
        if (DesertBus.IsRunning) GoToBusStop();
        else Run("bundle", new StartupApiClient.AdminBody { area = VaultArea, done = true }, "Đã sửa xe buýt.", GoToBusStop);
    }

    /// <summary>After the reload, waits for the farmer to stand in the restored world, then runs the jump's last step.</summary>
    private IEnumerator RunPendingAfterReload()
    {
        var action = pendingAfterReload;
        pendingAfterReload = null;
        yield return new WaitUntil(() => !StartupSession.IsOpening &&
                                         LocationManager.Instance?.CurrentLocation != null &&
                                         !LocationManager.Instance.IsWarping);
        // Let the saved session finish placing the farmer and restoring the clock first.
        yield return new WaitForSecondsRealtime(0.5f);
        action?.Invoke();
    }
}
