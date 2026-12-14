using System;
using System.Linq;
using UnityEngine;

/// <summary>
/// Coop and barn equipment on the client: the Incubator (101) and Ostrich Incubator (254) take an
/// egg and show it (Object.performObjectDropInAction: index + 1, or + 2 for brown and void eggs), the
/// Auto-Grabber (165) shows index 166 while it holds items and opens them in the chest menu
/// (Object.checkForAction case 165), and hay dropped into the Feed Hopper goes to the silos.
/// The server keeps the rules (CoopBarnEquipment.cs).
/// </summary>
internal static class CoopEquipmentView
{
    internal const string IncubatorId = "big_craftable_101", OstrichIncubatorId = "big_craftable_254",
        AutoGrabberId = "big_craftable_165";
    private const string HayId = "object_178";
    internal const int AutoGrabberIndex = 165, AutoGrabberFullIndex = 166;
    private static readonly string[] IncubatorEggs =
        { "object_107", "object_174", "object_176", "object_180", "object_182", "object_305", "object_442", "object_928" };
    private static bool pending;
    // A request cut off by a scene change (back to the title) never answers: start each scene unblocked.
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPendingOnSceneLoad() =>
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (_, _) => pending = false;

    internal static bool IsIncubator(string itemId) => itemId is IncubatorId or OstrichIncubatorId;

    /// <summary>The big-craftable index drawn for an incubator holding an egg.</summary>
    private static int IncubatorIndex(OnlinePlacedObject item)
    {
        int index = item.itemId == OstrichIncubatorId ? 254 : 101;
        if (string.IsNullOrEmpty(item.variant)) return index;
        return item.variant is "object_180" or "object_182" or "object_305" && index == 101 ? index + 2 : index + 1;
    }

    internal static Sprite CraftableSprite(int index)
    {
        Texture2D craftables = Resources.Load<NpcCatalog>("NpcCatalog")?.craftablesAtlas;
        return craftables == null ? null
            : AtlasSprites.FromTop(craftables, index % 8 * 16, index / 8 * 32, 16, 32, Vector2.zero, 16f, false);
    }

    internal static void Decorate(SpriteRenderer body, OnlinePlacedObject item)
    {
        if (body == null || item == null) return;
        if (IsIncubator(item.itemId))
        {
            Sprite sprite = CraftableSprite(IncubatorIndex(item));
            if (sprite != null) body.sprite = sprite;
        }
        else if (item.itemId == AutoGrabberId)
            body.gameObject.AddComponent<AutoGrabberSprite>().Bind(item.id);
    }

    private static OnlineChest GrabberChest(OnlineGameSnapshot snapshot, string id) =>
        snapshot?.chests == null ? null : Array.Find(snapshot.chests, chest => chest != null && chest.id == id);

    internal static bool HasItems(OnlineGameSnapshot snapshot, string grabberId) =>
        GrabberChest(snapshot, grabberId)?.slots?.Any(slot => slot != null && slot.amount > 0) == true;

    /// <summary>Action button on an incubator or an Auto-Grabber.</summary>
    internal static bool Use(OnlineGameState online, OnlinePlacedObject placed, InventorySlot selected)
    {
        if (online == null || placed == null) return false;
        if (placed.itemId == AutoGrabberId)
        {
            if (!HasItems(online.Snapshot, placed.id) || pending) return true;
            pending = true;
            online.OpenAutoGrabber(placed.id, error =>
            {
                pending = false;
                if (error != null) NpcConversation.ShowNotice(error);
            });
            return true;
        }
        if (!IsIncubator(placed.itemId)) return false;
        if (!string.IsNullOrEmpty(placed.variant))
        {
            long left = placed.readyAt - ((long)online.Snapshot.gameDay * 1440 + PlacedObjectsView.MinuteOfDay());
            NpcConversation.ShowNotice(left <= 0 ? "Trứng đang nở..."
                : $"Trứng đang được ấp: còn khoảng {left / 1440} ngày {left % 1440 / 60} giờ.");
            return true;
        }
        string held = selected?.amount > 0 ? selected.itemData?.itemId : null;
        string egg = held == null ? null : ItemQuality.BaseId(held);
        bool ostrich = placed.itemId == OstrichIncubatorId;
        bool fits = ostrich ? egg == "object_289" : egg != null && Array.IndexOf(IncubatorEggs, egg) >= 0;
        if (!fits)
        {
            if (held != null) NpcConversation.ShowNotice(ostrich ? "Máy ấp đà điểu chỉ nhận trứng đà điểu."
                : $"Máy ấp không nhận {selected.itemData.displayName}.");
            return true;
        }
        if (pending) return true;
        pending = true;
        online.Incubate(placed.id, held, error =>
        {
            pending = false;
            if (error != null) NpcConversation.ShowNotice(error);
            else GameAudio.Play("coin");
        });
        return true;
    }

    /// <summary>Feed Hopper drop-in: the held hay goes into the silos (Farm.tryToAddHay).</summary>
    internal static bool TryFillHopper(OnlineGameState online, OnlineRanchHome room, PlayerInventory inventory)
    {
        InventorySlot selected = inventory?.SelectedItem;
        if (online == null || room == null || selected?.itemData?.itemId != HayId || selected.amount <= 0) return false;
        if (pending) return true;
        pending = true;
        online.FillHopper(room.id, selected.amount, error =>
        {
            pending = false;
            if (error != null) NpcConversation.ShowNotice(error);
            else
            {
                GameAudio.Play("Ship");
                GameAudio.Play("grassyStep");
            }
        });
        return true;
    }
}

/// <summary>Object.showNextIndex for the Auto-Grabber: sprite 166 while it holds anything.</summary>
internal sealed class AutoGrabberSprite : MonoBehaviour
{
    private const float CheckSeconds = 0.5f;
    private string grabberId;
    private SpriteRenderer body;
    private float nextCheck;
    private bool shown;

    internal void Bind(string id)
    {
        grabberId = id;
        body = GetComponent<SpriteRenderer>();
        nextCheck = 0f;
    }

    private void Update()
    {
        if (Time.unscaledTime < nextCheck || body == null) return;
        nextCheck = Time.unscaledTime + CheckSeconds;
        var snapshot = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>()?.Snapshot;
        bool full = CoopEquipmentView.HasItems(snapshot, grabberId);
        if (full == shown && body.sprite != null) return;
        shown = full;
        Sprite sprite = CoopEquipmentView.CraftableSprite(full ? CoopEquipmentView.AutoGrabberFullIndex : CoopEquipmentView.AutoGrabberIndex);
        if (sprite != null) body.sprite = sprite;
    }
}
