using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Monsters/Duggy: waits invisible under diggable dirt. When the farmer stands on diggable ground
/// within two tiles, it pops up on the farmer's tile ("Duggy" sound): frames 0-3 rising every
/// 100 ms, 4-7 snapping every 220 ms while it hurts (DamageToFarmer 8), 8-9 burrowing back, then it
/// hides again where it is, leaving a hole (Back tile 0). It can only be hit while above ground.
/// </summary>
[RequireComponent(typeof(MineMonsterInstance))]
internal sealed class DuggyBurrow : MonoBehaviour
{
    internal const int Health = 40;
    private const int BiteDamage = 8;
    private const float Reach = 2.5f;

    private MineMonsterInstance monster;
    private MineMonsterSpawner floor;
    private SpriteRenderer body;
    private Collider2D hitbox;
    private CharacterMotor farmer;
    private int frame;
    private float nextFrameAt;
    private bool up;

    /// <summary>The 16 frames of Characters/Monsters/Duggy, 16x24 each, four to a row.</summary>
    internal static Sprite[] Frames()
    {
        Texture2D sheet = Resources.Load<NpcCatalog>("NpcCatalog")?.duggyAtlas;
        if (sheet == null) return null;
        var frames = new Sprite[16];
        for (int index = 0; index < frames.Length; index++)
        {
            int top = index / 4 * 24;
            frames[index] = AtlasSprites.FromTop(sheet, index % 4 * 16, top, 16, Mathf.Min(24, sheet.height - top),
                new Vector2(0.5f, 1f / 3f));
        }
        return frames;
    }

    private void Start()
    {
        monster = GetComponent<MineMonsterInstance>();
        floor = GetComponentInParent<MineMonsterSpawner>() ?? FindFirstObjectByType<MineMonsterSpawner>();
        body = GetComponent<SpriteRenderer>();
        hitbox = GetComponent<Collider2D>();
        monster.SelfDriven = true;
        Hide();
    }

    private void Hide()
    {
        up = false;
        frame = 0;
        monster.Hidden = true;
        monster.ContactDamage = 0;
        if (body != null) body.enabled = false;
        if (hitbox != null) hitbox.enabled = false;
    }

    private void Update()
    {
        if (farmer == null) farmer = monster.Target;
        if (farmer == null || floor == null) return;
        if (!up)
        {
            Vector2 offset = (Vector2)farmer.StandingPosition - (Vector2)transform.position;
            if (Mathf.Abs(offset.x) > Reach || Mathf.Abs(offset.y) > Reach || !floor.IsDiggable(farmer.StandingPosition)) return;
            // Pops up right under the farmer.
            transform.position = farmer.StandingPosition;
            GameAudio.Play("Duggy");
            up = true;
            monster.Hidden = false;
            if (body != null) body.enabled = true;
            if (hitbox != null) hitbox.enabled = true;
            frame = 0;
            nextFrameAt = Time.time + 0.1f;
            Show();
            return;
        }
        if (Time.time < nextFrameAt) return;
        frame++;
        if (frame >= 10) { Hide(); LeaveHole(); return; }
        // AnimateDown at 100 ms, then AnimateRight (biting) and AnimateUp at 220 ms.
        nextFrameAt = Time.time + (frame < 4 ? 0.1f : 0.22f);
        monster.ContactDamage = frame is >= 4 and < 8 ? BiteDamage : 0;
        Show();
    }

    /// <summary>
    /// Duggy.behaviorAtGameTick going under: the Back tile where it is becomes index 0, the mine sheet's
    /// hole (a Duggy can come up through it again: TileIndex 0 counts as diggable).
    /// </summary>
    private void LeaveHole()
    {
        Tilemap back = LocationManager.Instance?.CurrentLocation?.transform.Find("Back")?.GetComponent<Tilemap>();
        if (back == null) return;
        Vector3Int cell = back.WorldToCell(transform.position);
        TileBase hole = MapLightingData.TileFromSameSheet(back.GetTile(cell), 0);
        if (hole == null) return;
        if (!hole.name.EndsWith("_mine_0", System.StringComparison.Ordinal)) hole.name = "duggy_hole_mine_0";
        back.SetTile(cell, hole);
    }

    private void Show()
    {
        var frames = monster.Frames;
        if (body != null && frames != null && frame < frames.Length) body.sprite = frames[frame];
    }
}
