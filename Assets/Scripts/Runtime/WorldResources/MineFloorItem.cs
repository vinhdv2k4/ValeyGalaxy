using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A spawned object lying on a mine floor (MineShaft.getRandomItemForThisLevel, a mushroom floor's
/// mushrooms): picked up by hand. The server checks the floor and the tile and grants it; the mushrooms
/// are forage (quality, the Gatherer's second one, Foraging experience).
/// </summary>
internal sealed class MineFloorItem : MonoBehaviour
{
    private static readonly List<MineFloorItem> Items = new();
    private int objectIndex, mineLevel;
    private bool picking;

    internal void Setup(Sprite sprite, int index, int level)
    {
        objectIndex = index;
        mineLevel = level;
        var renderer = gameObject.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = WorldSortOrder.GetOrder(transform.position.y, -0.5f);
        // Objects stand in the way like the floor's stones.
        gameObject.AddComponent<BoxCollider2D>().size = new Vector2(0.8f, 0.8f);
    }

    private void OnEnable() => Items.Add(this);
    private void OnDisable() => Items.Remove(this);

    /// <summary>Picks up the floor item the farmer acts on, if any.</summary>
    internal static bool TryPick(Vector2? pointer, Vector3 standing, Vector2 facing)
    {
        if (!MineManager.IsInMine) return false;
        foreach (var item in Items)
        {
            if (item == null || item.picking) continue;
            Vector2 center = item.transform.position;
            Vector2 offset = center - (Vector2)standing;
            if (offset.sqrMagnitude > 1.45f * 1.45f) continue;
            bool hit = pointer.HasValue
                ? Mathf.Abs(pointer.Value.x - center.x) <= 0.55f && Mathf.Abs(pointer.Value.y - center.y) <= 0.55f
                : Vector2.Dot(offset.normalized, facing.normalized) >= 0.35f;
            if (!hit) continue;
            item.Pick();
            return true;
        }
        return false;
    }

    private void Pick()
    {
        var online = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>();
        if (online == null) return;
        picking = true;
        int x = Mathf.FloorToInt(transform.position.x), y = Mathf.FloorToInt(-transform.position.y);
        online.MineObject("forage", mineLevel, x, y, "object_" + objectIndex, (finds, error) =>
        {
            if (this == null) return;
            picking = false;
            if (error != null)
            {
                // Already taken on this visit: it just goes.
                if (ApiErrorCodes.Is(error, ApiErrorCodes.ResourceCollected)) { Destroy(gameObject); return; }
                NpcConversation.ShowNotice(error);
                return;
            }
            // GameLocation.checkAction: "pickUpItem", then "coin" 300 ms later.
            GameAudio.Play("pickUpItem");
            online.StartCoroutine(PlayLater("coin", 0.3f));
            if (finds != null)
                foreach (var find in finds)
                {
                    ItemData data = online.ResolveItem(find.itemId);
                    if (data != null) HudToast.ShowItem(data, Mathf.Max(1, find.amount));
                }
            Destroy(gameObject);
        });
    }

    private static System.Collections.IEnumerator PlayLater(string cue, float seconds)
    {
        yield return new WaitForSeconds(seconds);
        GameAudio.Play(cue);
    }
}
