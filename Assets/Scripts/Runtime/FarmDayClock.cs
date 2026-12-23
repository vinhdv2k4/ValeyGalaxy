using System;
using DailyEvents;
using UnityEngine;

/// <summary>Tracks game time and holds at 02:00 until the player starts a new day.</summary>
public sealed class FarmDayClock : MonoBehaviour
{
    // 06:00 to 02:00 is 120 ten-minute steps. The numbers come from the server (balance.json); these only
    // stand in until its first answer.
    private float secondsPerDay = 900f;
    private OnlineGameRules rules = new();
    [SerializeField] private int day = 1;
    [SerializeField] private int songIndex = 3;
    [SerializeField] private float dailyLuck = 0.001f;
    private float elapsed;
    private int weatherToday, weatherForTomorrow, weatherSnapshotDay;
    private static FarmDayClock instance;

    public static FarmDayClock Instance
    {
        get
        {
            if (instance == null && Application.isPlaying)
            {
                instance = FindAnyObjectByType<FarmDayClock>();
                if (instance == null) instance = new GameObject("Farm Day Clock").AddComponent<FarmDayClock>();
            }
            return instance;
        }
    }

    public int Day
    {
        get
        {
#if UNITY_EDITOR
            if (previewDay > 0) return previewDay;
#endif
            return day;
        }
    }
    internal bool IsChangingDay { get; set; }
    internal bool IsCutscenePaused { get; set; }
    /// <summary>The game is still loading the farmer's day: the clock waits.</summary>
    internal bool IsLoading { get; set; }
    /// <summary>
    /// The day's clock stands still: only while the game loads and on the night's screens. Menus, shops, talk,
    /// scenes, festivals and other windows do not stop it.
    /// </summary>
    internal bool IsClockStopped => IsChangingDay || IsLoading;
    /// <summary>
    /// Whatever holds the local farmer (menus, scenes, warps, festivals) also holds the monsters around and the
    /// weapon in hand, though the clock runs on.
    /// </summary>
    internal bool IsTimeStopped => IsChangingDay || IsCutscenePaused || NetworkPlayerController.LocalFarmerStopsTime;
    /// <summary>
    /// The time of the last ten-minute step the clock ran itself (Game1.performTenMinuteClockUpdate), 0 before
    /// the first one; putting the clock on (a resumed session, a festival's end) is no step.
    /// </summary>
    internal int LastStepTime { get; private set; }
    /// <summary>DayTimeMoneyBox.timeShakeTimer: the time shakes for 2 s at 24:00, 25:00 and 26:00.</summary>
    internal bool IsTimeShaking => Time.unscaledTime < shakeUntil;
    private float shakeUntil;
    public int WeatherForTomorrow
    {
        get
        {
#if UNITY_EDITOR
            if (previewDay > 0) return LocalWeather(previewDay + 1);
#endif
            return weatherForTomorrow;
        }
    }
    public bool IsRainingToday => FarmWeather.IsRain(CurrentWeather);
    internal bool IsSnowingToday => CurrentWeather == FarmWeather.Snow;
    internal bool IsRainingOutdoors(GameLocation location) =>
        IsRainingToday && location != null && location.IsOutdoors &&
        location.LocationName is not ("Desert" or "Summit" or "Mine") &&
        !MineManager.IsMineFloor(location.LocationName);
    internal int CurrentWeather
    {
        get
        {
#if UNITY_EDITOR
            if (previewDay > 0) return LocalWeather(previewDay);
#endif
            return weatherToday;
        }
    }
    public int SongIndex => Mathf.Clamp(songIndex, 1, 3);
    public float DailyLuck => dailyLuck;
    public float DayProgress
    {
        get
        {
#if UNITY_EDITOR
            if (previewDay > 0) return Mathf.Clamp01((previewTime / 100 * 60 + previewTime % 100 - 360) / 1200f);
#endif
            return Mathf.Clamp01(elapsed / Mathf.Max(1f, secondsPerDay));
        }
    }
    public float SecondsPerGameMinute => Mathf.Max(1f, secondsPerDay) / 1200f;

    /// <summary>Real seconds the clock has run since 6:00 this morning.</summary>
    internal float SecondsIntoDay => elapsed;
    /// <summary>The same in milliseconds, as the server keeps it (DayClock): also the counter before sleeping.</summary>
    internal long DayMs => (long)(elapsed * 1000f);
    /// <summary>Real seconds left before the day can be slept through (0: now).</summary>
    internal float SecondsToSleep => SkipSleepLock ? 0f : Mathf.Max(0f, rules.secondsToSleep - elapsed);
    internal bool CanSleep => SecondsToSleep <= 0f;
    /// <summary>Test tool of the admin panel; the server lets only admins end a day early.</summary>
    internal bool SkipSleepLock { get; set; }
    internal float RestEnergyPerSecond => rules.restEnergyPerSecond;
    internal int RestEnergyPerDay => rules.restEnergyPerDay;

    /// <summary>"9:05", minutes and seconds, rounded up so that 0:00 means done.</summary>
    internal static string Countdown(float seconds)
    {
        int left = Mathf.CeilToInt(Mathf.Max(0f, seconds));
        return $"{left / 60}:{left % 60:00}";
    }

    internal void ApplyRules(OnlineGameRules server)
    {
        if (server == null || server.secondsPerDay <= 0) return;
        elapsed *= server.secondsPerDay / secondsPerDay;
        rules = server;
        secondsPerDay = server.secondsPerDay;
    }

    public int TimeOfDay
    {
        get
        {
#if UNITY_EDITOR
            if (previewDay > 0) return previewTime;
#endif
            int minutes = 360 + Mathf.FloorToInt(DayProgress * 120f) * 10;
            return minutes / 60 * 100 + minutes % 60;
        }
    }
    /// <summary>Resumes a saved session's clock; inverse of TimeOfDay.</summary>
    internal void RestoreTimeOfDay(int time)
    {
        int minutes = Mathf.Clamp(time / 100 * 60 + time % 100, 360, 1560);
        elapsed = Mathf.Clamp01((minutes - 360) / 1200f) * Mathf.Max(1f, secondsPerDay);
        LastStepTime = 0;
        TimeTick?.Invoke();
    }

    /// <summary>Takes up a saved session's clock to the millisecond.</summary>
    internal void RestoreDayMs(long dayMs)
    {
        elapsed = Mathf.Clamp(dayMs / 1000f, 0f, secondsPerDay);
        LastStepTime = 0;
        TimeTick?.Invoke();
    }

    /// <summary>Moves the clock to the server's when the two have drifted apart.</summary>
    internal void Correct(long byMs)
    {
        int previous = TimeOfDay;
        elapsed = Mathf.Clamp(elapsed + byMs / 1000f, 0f, secondsPerDay);
        if (TimeOfDay != previous) TimeTick?.Invoke();
    }

    public event Action<int> DayStarted;
    public event Action TimeTick;
    /// <param name="serverLuck">Farmer.DailyLuck from the server, which decides it (fishing chests, mines, TV).</param>
    internal void RestoreDay(int serverDay, OnlineFarmWeather weather, float? serverLuck = null, int serverSong = 0)
    {
        if (serverDay < day) return;
        int previousWeather = weatherToday;
        if (serverDay > day)
        {
            day = serverDay;
            songIndex = (day + 1) % 3 + 1;
            elapsed = 0f;
            LastStepTime = 0;
            weatherToday = LocalWeather(day);
            weatherForTomorrow = LocalWeather(day + 1);
        }
        if (weather != null)
        {
            weatherSnapshotDay = day;
            weatherToday = weather.today;
            weatherForTomorrow = weather.tomorrow;
        }
        if (serverLuck.HasValue && serverDay == day) dailyLuck = serverLuck.Value;
        if (serverSong > 0 && serverDay == day) songIndex = serverSong;
        if (weatherToday != previousWeather) GameAudio.RefreshLocationMusic();
    }
    public FarmDate Date => new(Day);
    public int SeasonIndex => Date.SeasonIndex;
    public string CurrentSeason => Date.Season;

    private static int LocalWeather(int absoluteDay) =>
        FarmWeather.ForDay(absoluteDay, Guid.Empty, DailyEventAssets.Calendar);

    private void Awake()
    {
        if (instance == null)
        {
            instance = this;
            weatherToday = LocalWeather(day);
            weatherForTomorrow = LocalWeather(day + 1);
            gameObject.AddComponent<WorldRainView>();
        }
        else if (instance != this) { Destroy(gameObject); return; }
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void Update()
    {
#if UNITY_EDITOR
        if (previewDay > 0) return;
#endif
        if (IsClockStopped) return;
        int previous = TimeOfDay;
        // Real time, also through a slow frame; a computer that slept is put right by the server.
        elapsed = Mathf.Min(elapsed + Mathf.Min(Time.unscaledDeltaTime, LongestFrame), secondsPerDay);
        if (TimeOfDay == previous) return;
        LastStepTime = TimeOfDay;
        if (LastStepTime is 2400 or 2500 or 2600) shakeUntil = Time.unscaledTime + 2f;
        TimeTick?.Invoke();
    }

    private const float LongestFrame = 5f;

    /// <summary>Clock time (hhmm) when the last day ended; the server's winter Heater evening runs until it.</summary>
    public int LastBedTime { get; private set; }
    /// <summary><see cref="DayMs"/> when the last day ended.</summary>
    internal long LastDayMs { get; private set; }

    [ContextMenu("Advance Day")]
    public void AdvanceDay()
    {
#if UNITY_EDITOR
        if (previewDay > 0) return;
#endif
        LastBedTime = TimeOfDay;
        LastDayMs = DayMs;
        elapsed = 0f;
        LastStepTime = 0;
        day++;
        weatherToday = weatherSnapshotDay == day - 1 ? weatherForTomorrow : LocalWeather(day);
        weatherForTomorrow = LocalWeather(day + 1);
        if (!IsRainingToday)
            songIndex = (day - 1) % 28 == 0 ? 1 : songIndex % 3 + 1;
        dailyLuck = Mathf.Min(0.1f, UnityEngine.Random.Range(-100, 101) / 1000f);
        DayStarted?.Invoke(day);
        TimeTick?.Invoke();
        GameAudio.RefreshLocationMusic();
    }

#if UNITY_EDITOR
    private int previewDay, previewTime;

    internal void SetEventPreviewTime(int absoluteDay, int time)
    {
        previewDay = absoluteDay;
        previewTime = time;
        GameAudio.RefreshLocationMusic();
    }

    internal void ClearEventPreviewTime()
    {
        previewDay = 0;
        GameAudio.RefreshLocationMusic();
    }
#endif
}
