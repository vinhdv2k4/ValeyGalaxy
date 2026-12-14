using UnityEngine;

/// <summary>
/// Character.doEmote / updateEmote over a character's head: the bubble pops in (frames 0-3,
/// 20 ms each), the emote plays its four frames (250 ms each), then the bubble folds away.
/// Emotes are rows of TileSheets/emotes: 20 is the heart, 12 the angry face.
/// </summary>
internal sealed class NpcEmote : MonoBehaviour
{
    internal const int Heart = 20, Angry = 12;
    // NPC.draw: the emote is drawn 32 + 128 px above Position, its middle 2.75 tiles over the sprite bottom
    // (1.75 over the centre pivot of a 16x32 villager frame).
    private const float PopSeconds = 0.02f, EmoteSeconds = 0.25f, HeadHeight = 1.75f;

    private SpriteRenderer spriteRenderer;
    private Texture2D sheet;
    private int emote;
    private float startedAt;

    /// <summary>Shows <paramref name="emote"/> above <paramref name="character"/>; a new emote replaces the old.</summary>
    internal static void Play(Transform character, int emote) => Play(character, emote, HeadHeight);

    internal static void Play(Transform character, int emote, float height)
    {
        if (character == null) return;
        Texture2D sheet = Resources.Load<MilestoneSprites>("Cutscenes/MilestoneSprites")?.emotes;
        if (sheet == null) return;
        var existing = character.GetComponentInChildren<NpcEmote>();
        if (existing != null) Destroy(existing.gameObject);

        var host = new GameObject("Emote " + emote);
        host.transform.SetParent(character, false);
        host.transform.localPosition = Vector3.up * height;
        var bubble = host.AddComponent<NpcEmote>();
        bubble.spriteRenderer = host.AddComponent<SpriteRenderer>();
        bubble.spriteRenderer.sortingOrder = WorldSortOrder.LayerFront + 30;
        bubble.sheet = sheet;
        bubble.emote = emote;
        bubble.startedAt = Time.time;
        bubble.Show(0);
    }

    private void Update()
    {
        float t = Time.time - startedAt;
        const float popIn = 4 * PopSeconds, shown = 4 * EmoteSeconds;
        if (t < popIn) Show(Mathf.FloorToInt(t / PopSeconds));
        else if (t < popIn + shown) Show(emote + Mathf.FloorToInt((t - popIn) / EmoteSeconds));
        else if (t < popIn + shown + popIn) Show(3 - Mathf.FloorToInt((t - popIn - shown) / PopSeconds));
        else Destroy(gameObject);
    }

    private void Show(int frame) =>
        spriteRenderer.sprite = ItemData.CreateAtlasSprite(sheet, Mathf.Max(0, frame));
}
