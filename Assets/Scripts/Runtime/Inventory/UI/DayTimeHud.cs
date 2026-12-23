using UnityEngine;
using UnityEngine.UI;
using DailyEvents;

/// <summary>Updates the authored DayTimeHud prefab using the original clock atlas.</summary>
public sealed class DayTimeHud : MonoBehaviour
{
    [SerializeField] private ClockBitmapText dateText;
    [SerializeField] private ClockBitmapText timeText;
    [SerializeField] private Image weatherIcon;
    [SerializeField] private Image seasonIcon;
    [SerializeField] private RectTransform clockHand;
    [SerializeField] private Image[] moneyDigits = new Image[8];
    [SerializeField] private Sprite[] weatherSprites = new Sprite[8];
    [SerializeField] private Sprite[] seasonSprites = new Sprite[4];

    private FullInventoryMenuUI inventoryMenu;
    private int lastDay = -1;
    private int lastTime = -1;
    private int lastWeather = -1;
    private RectTransform timeRect;
    private Vector2 timeHome;
    private CanvasGroup group;
    // Game1.shortDayDisplayNameFromDayOfSeason: day 1 of every season is a Monday.
    private static readonly string[] Weekdays = { "T2", "T3", "T4", "T5", "T6", "T7", "CN" };

    private static DayTimeHud active;

    internal static bool IsPresent => active != null && active.isActiveAndEnabled;

    /// <summary>Screen rectangle (GUI coordinates) of the HUD money frame, for menus that redraw it on top.</summary>
    internal static Rect? MoneyFrameScreenRect
    {
        get
        {
            if (active == null || !active.isActiveAndEnabled) return null;
            var frame = active.transform.Find("Money Frame") as RectTransform;
            if (frame == null) return null;
            var corners = new Vector3[4];
            frame.GetWorldCorners(corners);
            Canvas canvas = frame.GetComponentInParent<Canvas>();
            Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            Vector2 min = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
            Vector2 max = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
            return new Rect(min.x, Screen.height - max.y, max.x - min.x, max.y - min.y);
        }
    }

    private void OnEnable() => active = this;

    private void OnDisable()
    {
        if (active == this) active = null;
    }

    private void Start()
    {
        inventoryMenu = GetComponentInParent<FullInventoryMenuUI>();
        // The journal button under the gold counter, and the "!" over the Help Wanted board.
        if (GetComponent<QuestLogButton>() == null) gameObject.AddComponent<QuestLogButton>();
        if (GetComponent<HelpWantedBoardMarker>() == null) gameObject.AddComponent<HelpWantedBoardMarker>();
        // The counter is drawn by MoneyDial, over the prefab's place for it.
        foreach (Image digit in moneyDigits) if (digit != null) digit.gameObject.SetActive(false);
        if (transform.Find("Money Frame")?.GetComponent<Image>() is Image frame) frame.enabled = false;
        group = GetComponent<CanvasGroup>();
        if (group == null) group = gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        Refresh(true);
    }

    private void Update()
    {
        // Faded, not switched off: menus still ask where the counter is.
        group.alpha = HudCanvas.IsShown ? 1f : 0f;
        MoneyDial.Update(inventoryMenu == null ? 0 : inventoryMenu.CurrentFunds, Time.unscaledDeltaTime);
        Refresh(false);
    }

    private void OnGUI()
    {
        GUI.depth = HudCanvas.ClockDepth;
        if (Event.current.type != EventType.Repaint || !HudCanvas.IsShown) return;
        Matrix4x4 previous = HudCanvas.Begin(HudCanvas.ClockDepth);
        // DayTimeMoneyBox.updatePosition: 300 px from the right edge, 8 from the top; the counter at +28, +172.
        MoneyDial.Draw(new Vector2(HudCanvas.Width - 300f + 28f, 8f + 172f), 4f);
        HudCanvas.End(previous);
    }

    private void Refresh(bool force)
    {
        FarmDayClock clock = FarmDayClock.Instance;
        if (clock == null || dateText == null || timeText == null || weatherIcon == null ||
            seasonIcon == null || clockHand == null)
            return;

        int day = Mathf.Max(1, clock.Day);
        float clockTicks = clock.DayProgress * 120f;
        int tenMinuteStep = Mathf.FloorToInt(clockTicks);
        int minutesSinceMidnight = (6 * 60 + tenMinuteStep * 10) % (24 * 60);
        int hour = minutesSinceMidnight / 60;
        int minute = minutesSinceMidnight % 60;

        if (force || day != lastDay)
        {
            // DayTimeMoneyBox.draw: "Mon. 1".
            dateText.SetText($"{Weekdays[(day - 1) % 7]}. {((day - 1) % 28) + 1}");
            int season = ((day - 1) / 28) % 4;
            if (season < seasonSprites.Length) seasonIcon.sprite = seasonSprites[season];
            lastDay = day;
        }
        // Weather icon display index.
        int weatherIndex = clock.CurrentWeather switch
        {
            FarmWeather.Rain => 4,
            FarmWeather.Storm => 5,
            FarmWeather.Festival => 1,
            FarmWeather.Snow => 7,
            FarmWeather.Wind => clock.SeasonIndex == 2 ? 6 : 3,
            _ => 2
        };
        if ((force || weatherIndex != lastWeather) && weatherIndex < weatherSprites.Length)
        {
            weatherIcon.sprite = weatherSprites[weatherIndex];
            lastWeather = weatherIndex;
        }
        if (force || tenMinuteStep != lastTime)
        {
            timeText.SetText($"{(hour % 12 == 0 ? 12 : hour % 12)}:{minute:00} {(hour < 12 ? "SA" : "CH")}");
            lastTime = tenMinuteStep;
        }
        // DayTimeMoneyBox.draw: red from 24:00 (timeOfDay >= 2400); while time stands still the text blinks
        // at half strength every other second (not during a fade).
        bool timeStopped = clock.IsClockStopped && LocationManager.Instance?.IsWarping != true && Time.unscaledTime % 2f <= 1f;
        timeText.SetMainColor(clock.TimeOfDay >= 2400 ? new Color32(255, 0, 0, 255)
            : timeStopped ? new Color32(34, 17, 34, 128) : new Color32(34, 17, 34, 255));
        // timeShakeTimer: up to 2 pixels each way, every frame.
        if (timeRect == null)
        {
            timeRect = timeText.transform as RectTransform;
            if (timeRect != null) timeHome = timeRect.anchoredPosition;
        }
        if (timeRect != null)
            timeRect.anchoredPosition = timeHome + (clock.IsTimeShaking
                ? new Vector2(Random.Range(-2, 3), Random.Range(-2, 3)) : Vector2.zero);
        // DayTimeMoneyBox.draw rotates around (3,17) from the sprite's top left.
        int time = clock.TimeOfDay;
        int minuteTens = time % 100 / 10;
        float dialTime = time - time % 100 + (int)(minuteTens * 16.66f) +
            (clockTicks - tenMinuteStep) * 16.6f;
        clockHand.localEulerAngles = new Vector3(0f, 0f, -180f - 180f * Mathf.Clamp01((dialTime - 600f) / 2000f));
    }
}
