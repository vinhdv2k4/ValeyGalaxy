using UnityEngine;

/// <summary>
/// DayTimeMoneyBox.questButton: the journal button under the gold counter, shown while the farmer
/// has quests. Its "!" pulses while something is new or a reward waits (hasNewQuestActivity), and an
/// arrow points at it for six seconds when a new quest arrives (PingQuestLog).
/// </summary>
internal sealed class QuestLogButton : MonoBehaviour
{
    private const float PingSeconds = 6f;
    private static QuestLogButton active;

    private OnlineGameState online;
    private int checkedVersion = -1;
    private int questCount;
    private bool newActivity;
    private int newCount;
    private float pingUntil;

    private void OnEnable() => active = this;
    private void OnDisable() { if (active == this) active = null; }

    internal static void DismissPing()
    {
        if (active != null) active.pingUntil = 0f;
    }

    private void Update()
    {
        if (online == null) online = FindFirstObjectByType<OnlineGameState>();
        var snapshot = online != null ? online.Snapshot : null;
        if (snapshot == null || snapshot.version == checkedVersion) return;
        bool firstLook = checkedVersion < 0;
        checkedVersion = snapshot.version;
        var quests = QuestJournalSource.Build(snapshot);
        int fresh = 0;
        foreach (var quest in quests) if (quest.ShowNew) fresh++;
        if (!firstLook && fresh > newCount) pingUntil = Time.unscaledTime + PingSeconds;
        newCount = fresh;
        questCount = quests.Count;
        newActivity = QuestJournalSource.HasNewActivity(snapshot);
    }

    /// <summary>Where the button sits: below the right end of the gold counter, at its 4x scale.</summary>
    private static Rect? ButtonRect()
    {
        if (DayTimeHud.MoneyFrameScreenRect is not Rect money) return null;
        float scale = money.width / 260f;
        return new Rect(money.x + 192f * scale, money.y + 68f * scale, 44f * scale, 46f * scale);
    }

    private void OnGUI()
    {
        if (questCount == 0 || GameUi.IsMenuOrInventoryOpen || QuestLogMenu.IsOpen) return;
        if (ButtonRect() is not Rect button) return;
        float scale = button.width / 44f;
        GUI.depth = 10;
        Vector2 mouse = Event.current.mousePosition;
        if (Event.current.type == EventType.Repaint)
        {
            StardewUiAtlas.DrawCursorsSprite(button, new Rect(383, 493, 11, 14));
            if (newActivity)
            {
                float pulse = 1f / (Mathf.Max(300f, Mathf.Abs(Time.unscaledTime * 1000f % 1000f - 500f)) / 500f);
                Vector2 jitter = pulse > 1f ? new Vector2(Random.Range(-1, 2), Random.Range(-1, 2)) * scale : Vector2.zero;
                var mark = new Rect(button.x + 24f * scale - 2f * 4f * scale * pulse, button.y + 32f * scale - 4f * 4f * scale * pulse,
                    3f * 4f * scale * pulse, 8f * 4f * scale * pulse);
                mark.position += jitter;
                StardewUiAtlas.DrawCursorsSprite(mark, new Rect(395, 497, 3, 8));
            }
            if (Time.unscaledTime < pingUntil)
            {
                int frame = (int)((pingUntil - Time.unscaledTime) * 1000f / 200f) % 2;
                StardewUiAtlas.DrawCursorsSprite(new Rect(button.x - 16f * scale, button.yMax + 8f * scale, 64f * scale, 64f * scale),
                    new Rect(128 + frame * 16, 208, 16, 16));
            }
        }
        if (button.Contains(mouse) && Event.current.type == EventType.MouseDown && Event.current.button == 0)
        {
            Event.current.Use();
            QuestLogMenu.Open(online, () => DailyEventPlayer.Active?.OpenJournal());
        }
    }
}
