using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// DayTimeMoneyBox's buttons under the money counter: the journal (shown while the farmer has quests),
/// whose "!" pulses every three seconds while something is new or a reward waits, with an arrow under it
/// for six seconds when a finished quest's reward waits (PingQuestLog); and the zoom buttons (an option).
/// </summary>
internal sealed class QuestLogButton : MonoBehaviour
{
    private const float PingMs = 6000f;
    private static QuestLogButton active;

    private OnlineGameState online;
    private int checkedVersion = -1, checkedDay = -1;
    private int questCount, waitingCount;
    private bool newActivity;
    private HashSet<string> storyKeys;
    private readonly Dictionary<string, bool> storyDone = new();
    private readonly Dictionary<string, OnlineSpecialOrder> orders = new();
    // Quest.id of those that only move on (Farmer.removeQuest): Mr. Qi's hunt and "Rat Problem".
    private static readonly HashSet<string> Silent = new() { "story2", "story3", "story4", "story5", "story26" };
    private static readonly HashSet<string> CancelledKeys = new();
    private float pingMs, pulseMs, untilPulseMs;

    private void OnEnable() => active = this;
    private void OnDisable() { if (active == this) active = null; }

    internal static void DismissPing()
    {
        if (active != null) active.pingMs = 0f;
    }

    /// <summary>The farmer gives this quest up: it leaves the journal without having been completed.</summary>
    internal static void Cancelled(string key) => CancelledKeys.Add(key);

    private void Update()
    {
        float elapsed = Time.unscaledDeltaTime * 1000f;
        if (pingMs > 0f) pingMs -= elapsed;
        if (pulseMs > 0f) pulseMs -= elapsed;
        untilPulseMs -= elapsed;
        if (untilPulseMs <= 0f)
        {
            untilPulseMs = 3000f;
            if (newActivity) pulseMs = 1000f;
        }

        if (online == null) online = FindFirstObjectByType<OnlineGameState>();
        var snapshot = online != null ? online.Snapshot : null;
        if (snapshot == null || snapshot.version == checkedVersion) return;
        checkedVersion = snapshot.version;
        List<IJournalQuest> quests = QuestJournalSource.Build(snapshot);
        questCount = quests.Count;
        newActivity = QuestJournalSource.HasNewActivity(snapshot);

        // questsDirty (the save loaded, a quest done) and doMorningStuff, with a reward waiting.
        int waiting = 0;
        var stories = new HashSet<string>();
        foreach (IJournalQuest quest in quests)
        {
            if (quest.ShowComplete) waiting++;
            if (quest is StoryQuest or LetterQuest or MuseumQuest) stories.Add(quest.Key);
        }
        if (waiting > 0 && (waiting > waitingCount || snapshot.gameDay != checkedDay)) pingMs = PingMs;
        waitingCount = waiting;
        checkedDay = snapshot.gameDay;

        // Farmer.addQuest (a letter's or an event's quest): Farmer.cs.2011. Help Wanted ones come without it, and those that
        // follow a finished quest with "Journal Updated".
        bool added = storyKeys != null && !stories.IsSubsetOf(storyKeys), completed = AnnounceStory(snapshot, added);
        if (added && !completed) HudToast.ShowTyped(QuestTextRenderer.String("Farmer.cs.2011"), HudToast.Quest);
        AnnounceOrders(snapshot);
        storyKeys = stories;
    }

    /// <summary>Quest.questComplete of the story quests, which end wherever the farmer is.</summary>
    private bool AnnounceStory(OnlineGameSnapshot snapshot, bool added)
    {
        var now = new Dictionary<string, bool>();
        foreach (var quest in snapshot.quests?.story ?? System.Array.Empty<OnlineStoryQuest>()) now[quest.key] = quest.completed;
        bool any = false;
        foreach (var (key, done) in storyDone)
        {
            bool open = now.TryGetValue(key, out bool complete);
            if (done || (open ? !complete : Silent.Contains(key) || CancelledKeys.Contains(key))) continue;
            any = true;
            // Its gold waits in the journal.
            if (open) HudToast.ShowTyped(QuestTextRenderer.String("Quest.cs.13636"), HudToast.Quest);
        }
        if (any && added) HudToast.ShowTyped(QuestTextRenderer.String("Quest.cs.13636"), HudToast.Quest);
        if (any) GameAudio.Play("questcomplete");
        storyDone.Clear();
        foreach (var (key, complete) in now) storyDone[key] = complete;
        return any;
    }

    /// <summary>SpecialOrder.Update and OrderObjective.CheckCompletion: an order done, or one of its objectives met.</summary>
    private void AnnounceOrders(OnlineGameSnapshot snapshot)
    {
        var active = snapshot.orders?.active ?? System.Array.Empty<OnlineSpecialOrder>();
        foreach (var order in active)
        {
            if (!orders.TryGetValue(order.id, out var before) || before.complete) continue;
            if (order.complete) { GameAudio.Play("questcomplete"); continue; }
            for (int i = 0; i < order.objectives.Length; i++)
                if (order.objectives[i].Complete && !before.objectives[i].Complete)
                    GameAudio.Play(order.objectives[i].goal == "Donate" ? "newArtifact" : "jingle1");
        }
        orders.Clear();
        foreach (var order in active) orders[order.id] = order;
    }

    // DayTimeMoneyBox.updatePosition, in HUD pixels.
    private static Rect Quests => new(HudCanvas.Width - 300f + 212f, 8f + 240f, 44f, 46f);
    private static Rect ZoomOut => new(HudCanvas.Width - 300f + 92f, 8f + 244f, 28f, 32f);
    private static Rect ZoomIn => new(HudCanvas.Width - 300f + 124f, 8f + 244f, 28f, 32f);
    internal const string ZoomButtonsPref = "GameMenu.ZoomButtons";
    private static bool HasZoomButtons => PlayerPrefs.GetInt(ZoomButtonsPref, 0) != 0;

    /// <summary>DayTimeMoneyBox.isWithinBounds: the buttons take the mouse from the world.</summary>
    internal static bool IsPointerOver(Vector2 mouseScreen)
    {
        if (active == null || !HudCanvas.IsShown) return false;
        Vector2 at = new Vector2(mouseScreen.x, Screen.height - mouseScreen.y) / HudCanvas.Scale;
        return active.questCount > 0 && Quests.Contains(at) ||
            HasZoomButtons && (ZoomIn.Contains(at) || ZoomOut.Contains(at));
    }

    private void OnGUI()
    {
        GUI.depth = HudCanvas.ClockDepth;
        if (!HudCanvas.IsShown) return;
        Matrix4x4 previous = HudCanvas.Begin(HudCanvas.ClockDepth);
        Vector2 mouse = Event.current.mousePosition;
        bool zoom = HasZoomButtons, free = !GameUi.IsMenuOrInventoryOpen;
        if (Event.current.type == EventType.Repaint)
        {
            if (questCount > 0) DrawQuests();
            if (zoom)
            {
                StardewUiAtlas.DrawCursorsSprite(ZoomIn, new Rect(184, 345, 7, 8),
                    new Color(1f, 1f, 1f, CameraFollow.ZoomLevel >= CameraFollow.MaximumZoom ? 0.5f : 1f));
                StardewUiAtlas.DrawCursorsSprite(ZoomOut, new Rect(177, 345, 7, 8),
                    new Color(1f, 1f, 1f, CameraFollow.ZoomLevel <= CameraFollow.MinimumZoom ? 0.5f : 1f));
            }
            string hover = !free ? null : zoom && ZoomIn.Contains(mouse) ? "Phóng to" : zoom && ZoomOut.Contains(mouse) ? "Thu nhỏ"
                : questCount > 0 && Quests.Contains(mouse) ? "Nhật ký (J)" : null;
            if (hover != null) GameText.DrawHoverText(hover, GameText.Face.Dialogue, HudCanvas.Width, HudCanvas.Height);
        }
        else if (free && Event.current.type == EventType.MouseDown && Event.current.button == 0)
        {
            if (questCount > 0 && Quests.Contains(mouse))
            {
                Event.current.Use();
                if (LocationManager.LocalFarmerComponent<CharacterMotor>()?.IsMovementEnabled != false)
                    QuestLogMenu.Open(online, () => DailyEventPlayer.Active?.OpenJournal());
            }
            else if (zoom && ZoomIn.Contains(mouse)) StepZoom(5);
            else if (zoom && ZoomOut.Contains(mouse)) StepZoom(-5);
        }
        HudCanvas.End(previous);
    }

    private static void StepZoom(int step)
    {
        Event.current.Use();
        int percent = Mathf.RoundToInt(CameraFollow.ZoomLevel * 100f);
        float next = Mathf.Clamp((percent - percent % 5 + step) / 100f, CameraFollow.MinimumZoom, CameraFollow.MaximumZoom);
        if (Mathf.Approximately(next, CameraFollow.ZoomLevel)) return;
        CameraFollow.ZoomLevel = next;
        GameAudio.Play("drumkit6");
    }

    private void DrawQuests()
    {
        Rect button = Quests;
        StardewUiAtlas.DrawCursorsSprite(new Rect(button.x, button.y, 44f, 56f), new Rect(383, 493, 11, 14));
        if (pulseMs > 0f)
        {
            float pulse = 1f / (Mathf.Max(300f, Mathf.Abs((int)pulseMs % 1000 - 500)) / 500f), size = 4f * pulse;
            Vector2 at = new Vector2(button.x + 24f, button.y + 32f) - new Vector2(2f, 4f) * size;
            if (pulse > 1f) at += new Vector2(Random.Range(-1, 2), Random.Range(-1, 2));
            StardewUiAtlas.DrawCursorsSprite(new Rect(at.x, at.y, 3f * size, 8f * size), new Rect(395, 497, 3, 8));
        }
        if (pingMs > 0f)
            StardewUiAtlas.DrawCursorsSprite(new Rect(button.x - 16f, button.yMax + 8f, 64f, 64f),
                new Rect((int)pingMs / 200 % 2 == 0 ? 128 : 144, 208, 16, 16));
    }
}
