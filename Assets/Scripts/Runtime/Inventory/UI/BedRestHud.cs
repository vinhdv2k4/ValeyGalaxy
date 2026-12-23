using UnityEngine;

/// <summary>
/// The box over the toolbar while the farmer lies in bed: the time of day, the energy, what resting can still give
/// today, and how long until the day can be slept through.
/// </summary>
internal sealed class BedRestHud : MonoBehaviour
{
    private NetworkCharacterStats stats;
    private string text;
    private float nextText;

    private void Awake() => enabled = false;

    internal void Show(NetworkCharacterStats farmer)
    {
        stats = farmer;
        nextText = 0f;
        enabled = true;
    }

    internal void Hide() => enabled = false;

    private void Update()
    {
        var clock = FarmDayClock.Instance;
        if (clock == null || stats == null || Time.unscaledTime < nextText) return;
        nextText = Time.unscaledTime + 0.2f;
        int time = clock.TimeOfDay;
        int left = Mathf.Max(0, clock.RestEnergyPerDay - stats.RestedOn(clock.Day));
        string energy = stats.Stamina >= stats.MaxStamina ? "đã đầy" : left == 0 ? "hôm nay không hồi thêm" : $"còn hồi được {left}";
        text = $"Đang nằm nghỉ · {time / 100 % 24:00}:{time % 100:00}\n" +
               $"Năng lượng: {stats.Stamina}/{stats.MaxStamina} ({energy})\n" +
               (clock.CanSleep ? "Đã có thể ngủ qua ngày.\n"
                   : $"Ngủ qua ngày sau: {FarmDayClock.Countdown(clock.SecondsToSleep)}\n") +
               "Bấm phím bất kỳ để dậy.";
    }

    private void OnGUI()
    {
        if (string.IsNullOrEmpty(text) || Event.current.type != EventType.Repaint) return;
        GUI.depth = HudCanvas.MessageDepth;
        Matrix4x4 old = HudCanvas.Begin(HudCanvas.MessageDepth);
        Vector2 size = GameText.HoverSize(text, GameText.Face.Small);
        GameText.DrawHoverBox(new Rect((HudCanvas.Width - size.x) / 2f, HudCanvas.Height - size.y - 160f, size.x, size.y),
            text, GameText.Face.Small, 1f);
        HudCanvas.End(old);
    }
}
