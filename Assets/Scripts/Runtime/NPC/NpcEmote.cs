using UnityEngine;

/// <summary>
/// Character.doEmote / updateEmote over a character's head: the bubble pops in (frames 0-3, two ticks each), the
/// emote plays its four frames (16 ticks each), then the bubble folds away.
/// Emotes are rows of TileSheets/emotes: 20 is the heart, 12 the angry face.
/// </summary>
internal sealed class NpcEmote : MonoBehaviour
{
    internal const int Heart = 20, Angry = 12;
    // The timers run past 20 and 250 ms in steps of a 60th of a second.
    private const float PopSeconds = 2f / 60f, EmoteSeconds = 16f / 60f;
    internal const float Seconds = 8 * PopSeconds + 4 * EmoteSeconds;

    // NPC.draw and Farmer.draw: 160 px above Position, so its middle is 2.5 tiles over the standing point.
    // Game1._draw, for an event's actors: 140 px above it, lower for women and children.
    private const float HeadHeight = 2.5f, EventHeight = 140f / 64f, ChildLower = 0.5f, WomanLower = 10f / 64f;

    private SpriteRenderer spriteRenderer;
    private Texture2D sheet;
    private int emote;
    private float startedAt;
    private bool sorted;

    /// <summary>Shows <paramref name="emote"/> above <paramref name="character"/>, unless one is still there.</summary>
    internal static void Play(Transform character, int emote)
    {
        if (character == null) return;
        float height = StandingHeight(character) - character.position.y;
        bool acts = HudCanvas.IsEventUp && !character.TryGetComponent(out CharacterMotor _);
        Play(character, emote, height + (acts ? EventHeightOf(character.name) : HeadHeight), acts);
    }

    /// <summary>Character.isEmoting = false: the bubble there now goes at once.</summary>
    internal static void Clear(Transform character)
    {
        NpcEmote shown = character == null ? null : character.GetComponentInChildren<NpcEmote>();
        if (shown == null) return;
        shown.transform.SetParent(null);
        Destroy(shown.gameObject);
    }

    /// <param name="inEvent">An event's actors have theirs over the whole map, everyone else at their own depth.</param>
    internal static void Play(Transform character, int emote, float height, bool inEvent = false)
    {
        if (character == null) return;
        Texture2D sheet = Resources.Load<MilestoneSprites>("Cutscenes/MilestoneSprites")?.emotes;
        if (sheet == null || character.GetComponentInChildren<NpcEmote>() != null) return;

        var host = new GameObject("Emote " + emote);
        host.transform.SetParent(character, false);
        host.transform.localPosition = Vector3.up * height;
        var bubble = host.AddComponent<NpcEmote>();
        bubble.spriteRenderer = host.AddComponent<SpriteRenderer>();
        // The farmer is sorted as a group: inside it the emote only has to be on top.
        bubble.sorted = !inEvent && !character.TryGetComponent(out CharacterMotor _);
        bubble.spriteRenderer.sortingOrder = inEvent ? WorldSortOrder.LayerAlwaysFront + 30 : WorldSortOrder.LayerFront + 30;
        bubble.sheet = sheet;
        bubble.emote = emote;
        bubble.startedAt = Time.time;
        bubble.LateUpdate();
        bubble.Show(0);
    }

    /// <summary>Character.getStandingY: festival actors are a bare sprite, whose feet are a quarter of a tile below it.</summary>
    internal static float StandingHeight(Transform character) =>
        character.TryGetComponent(out CharacterMotor farmer) ? farmer.StandingPosition.y :
        character.TryGetComponent(out SpriteRenderer _) ? character.position.y - NpcSprites.FeetOffset.y : character.position.y;

    /// <summary>The middle of an event actor's emote over the standing point.</summary>
    internal static float EventHeightOf(string name) => name switch
    {
        "Jas" or "Vincent" or "Leo" => EventHeight - ChildLower,
        "Abigail" or "Caroline" or "Emily" or "Evelyn" or "Haley" or "Jodi" or "Leah" or "Marnie" or "Maru" or "Pam" or
            "Penny" or "Robin" or "Sandy" => EventHeight - WomanLower,
        _ => EventHeight
    };

    private void Update()
    {
        int frame = FrameAt(emote, Time.time - startedAt);
        if (frame >= 0) Show(frame);
        else Destroy(gameObject);
    }

    /// <summary>The picture of the emotes' sheet <paramref name="t"/> seconds after doEmote, or -1 once it is over.</summary>
    internal static int FrameAt(int emote, float t)
    {
        const float popIn = 4 * PopSeconds, shown = 4 * EmoteSeconds;
        if (t < popIn) return Mathf.FloorToInt(t / PopSeconds);
        if (t < popIn + shown) return emote + Mathf.FloorToInt((t - popIn) / EmoteSeconds);
        return t < popIn + shown + popIn ? Mathf.Max(0, 3 - Mathf.FloorToInt((t - popIn - shown) / PopSeconds)) : -1;
    }

    private void LateUpdate()
    {
        if (sorted && transform.parent != null)
            spriteRenderer.sortingOrder = WorldSortOrder.GetOrder(StandingHeight(transform.parent), 0f, 1);
    }

    private void Show(int frame) =>
        spriteRenderer.sprite = ItemData.CreateAtlasSprite(sheet, Mathf.Max(0, frame));
}
