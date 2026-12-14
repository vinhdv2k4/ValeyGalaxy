using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Gunther's counter in the museum (ArchaeologyHouse Buildings "Action Gunther" at 3, 9; he stands
/// behind it at 3, 8). Talking to him offers to donate, when the bag holds a piece the museum lacks,
/// and to collect the rewards the collection has earned. Donating opens a list of those pieces.
/// </summary>
internal sealed class MuseumCounter : MonoBehaviour
{
    internal static readonly Vector2Int GuntherTile = new(3, 8);
    private static readonly Vector2Int CounterTile = new(3, 9);
    private const string Location = "ArchaeologyHouse";
    private const float Reach = 2.2f;

    private static MuseumCounter menu;
    private OnlineGameState online;
    private PlayerInventory inventory;
    private bool busy;
    private int openedFrame;
    private string notice;
    private Vector2 scroll;

    internal static bool IsOpen => menu != null;

    internal static void Close()
    {
        if (menu != null) Destroy(menu.gameObject);
        menu = null;
    }

    /// <summary>The action button at the counter or on Gunther.</summary>
    internal static bool TryUse(Vector2? pointer, Vector3 standing, Vector2 facing, PlayerInventory inventory,
        OnlineGameState online)
    {
        var location = LocationManager.Instance?.CurrentLocation;
        if (location == null || location.LocationName != Location || online?.Snapshot == null) return false;
        Vector2 counter = location.TileCenter(CounterTile.x, CounterTile.y);
        Vector2 gunther = location.TileCenter(GuntherTile.x, GuntherTile.y);
        if (((Vector2)standing - counter).sqrMagnitude > Reach * Reach) return false;
        Vector2 target = pointer ?? (Vector2)standing + (facing.sqrMagnitude > 0.001f ? facing.normalized : Vector2.up);
        bool onCounter = (target - counter).sqrMagnitude <= 0.6f * 0.6f || (target - gunther).sqrMagnitude <= 0.8f * 0.8f;
        if (!onCounter) return false;
        Talk(online, inventory);
        return true;
    }

    /// <summary>LibraryMuseum's Gunther: what he says depends on what the farmer can do here now.</summary>
    private static void Talk(OnlineGameState online, PlayerInventory inventory)
    {
        var snapshot = online.Snapshot;
        int[] donated = snapshot.museumDonations ?? Array.Empty<int>();
        int rewards = snapshot.museumRewardsPending?.Length ?? 0;
        bool canDonate = Donatable(inventory, donated).Any();
        var options = new List<(string, Action)>();
        if (canDonate) options.Add(("Quyên góp cho bảo tàng", () => Open(online, inventory)));
        if (rewards > 0) options.Add(($"Nhận phần thưởng ({rewards})", () => Collect(online)));
        if (donated.Length > 0) options.Add(("Sắp xếp lại hiện vật", MuseumDisplay.StartArranging));

        if (options.Count == 0)
        {
            string line = donated.Length >= MuseumPieces.Total
                ? "Bộ sưu tập đã hoàn chỉnh! Thung lũng này mãi biết ơn bạn."
                : donated.Length > 0
                    ? "Hiện bạn chưa có món nào bảo tàng còn thiếu. Cứ đào bới và đập đá thêm nhé, biết đâu lại tìm được thứ gì hay."
                    : "Chào bạn! Tôi là Gunther, người trông coi bảo tàng và thư viện. Nếu tìm được cổ vật hay khoáng vật nào, hãy mang tới đây nhé.";
            NpcConversation.ShowPages("Gunther", new List<NpcDialoguePage> { new(line, 0) });
            return;
        }
        options.Add(("Thôi", () => { }));
        NpcConversation.ShowChoices($"Gunther: Bảo tàng đang có {donated.Length}/{MuseumPieces.Total} hiện vật. Bạn cần gì?", options);
    }

    private static IEnumerable<int> Donatable(PlayerInventory inventory, int[] donated)
    {
        if (inventory == null) yield break;
        for (int i = 0; i < inventory.TotalCapacity; i++)
        {
            var slot = inventory.GetSlot(i);
            if (slot != null && !slot.IsEmpty && slot.Data != null && MuseumPieces.CanDonate(slot.Data.itemId, donated))
                yield return i;
        }
    }

    private static void Open(OnlineGameState online, PlayerInventory inventory)
    {
        Close();
        var go = new GameObject("Museum donation menu");
        menu = go.AddComponent<MuseumCounter>();
        menu.online = online;
        menu.inventory = inventory;
        menu.openedFrame = Time.frameCount;
        GameAudio.Play("bigSelect");
        InputController.SuppressWorldUseAfterModal();
    }

    /// <summary>Gunther hands over every reward that fits; each is shown as it is received.</summary>
    private static void Collect(OnlineGameState online)
    {
        InputController.SuppressWorldUseAfterModal();
        online.ClaimMuseumRewards((received, error) =>
        {
            if (!string.IsNullOrEmpty(error)) { NpcConversation.ShowNotice(error); return; }
            var player = online.GetComponent<NetworkPlayerController>();
            foreach (var reward in received ?? Array.Empty<OnlineMuseumClaimed>())
            {
                string text = RewardText(online, reward, out Sprite icon);
                if (player != null) player.PresentReward(icon, text, "getNewSpecialItem");
                else NpcConversation.ShowNotice(text);
            }
            int left = online.Snapshot?.museumRewardsPending?.Length ?? 0;
            if (left > 0 && player != null)
                player.PresentReward(null, $"Còn {left} phần thưởng chưa nhận vì túi đã đầy.", "cancel");
        });
    }

    private static string RewardText(OnlineGameState online, OnlineMuseumClaimed reward, out Sprite icon)
    {
        icon = null;
        if (!string.IsNullOrEmpty(reward.itemId))
        {
            var item = online.ResolveItem(reward.itemId);
            icon = item?.GetIcon();
            string name = item != null ? item.displayName : reward.itemId;
            return reward.amount > 1 ? $"Gunther tặng bạn {reward.amount} {name}." : $"Gunther tặng bạn {name}.";
        }
        if (!string.IsNullOrEmpty(reward.recipe)) return $"Bạn đã học công thức chế tạo: {reward.recipe}.";
        return reward.flag switch
        {
            "canUnderstandDwarves" => "Gunther tặng bạn Sách dịch tiếng Người Lùn! Giờ bạn hiểu được người lùn nói gì.",
            "rustyKey" => "Gunther tặng bạn một chiếc Chìa khóa gỉ. Nghe nói nó mở được cống ngầm trong thị trấn...",
            _ => "Bạn đã nhận phần thưởng của bảo tàng."
        };
    }

    // ----- The donation list -----

    private void Update()
    {
        if (menu != this) return;
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true || LocationManager.Instance?.IsWarping == true) Close();
    }

    private void OnDestroy()
    {
        if (menu == this) menu = null;
    }

    private void OnGUI()
    {
        if (menu != this || online?.Snapshot == null) return;
        GUI.depth = -50;
        const float width = 720f, height = 520f;
        float scale = Mathf.Min(1f, (Screen.width - 32f) / width, (Screen.height - 32f) / height);
        Matrix4x4 previous = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - width * scale) / 2f, (Screen.height - height * scale) / 2f, 0f),
            Quaternion.identity, new Vector3(scale, scale, 1f));
        try { DrawMenu(width, height); }
        finally { GUI.matrix = previous; }
    }

    private void DrawMenu(float width, float height)
    {
        StardewUiAtlas.DrawGameMenuFrame(new Rect(0, 0, width, height));
        int[] donated = online.Snapshot.museumDonations ?? Array.Empty<int>();
        int artifacts = donated.Count(MuseumPieces.IsArtifact);
        GameText.Draw(new Rect(40, 28, width - 80, 44), "Quyên góp cho bảo tàng", GameText.Face.Dialogue, centered: true);
        GameText.Draw(new Rect(40, 72, width - 80, 30),
            $"Đã có {donated.Length}/{MuseumPieces.Total} hiện vật · cổ vật {artifacts}/{MuseumPieces.Artifacts.Length}" +
            $" · khoáng vật {donated.Length - artifacts}/{MuseumPieces.Minerals.Length}", GameText.Face.Small, centered: true);

        Rect close = new(width - 56, 12, 44, 44);
        StardewUiAtlas.DrawCursorsSprite(close, StardewUiAtlas.UpperRightCloseButtonRect);
        bool canClick = !busy && Time.frameCount != openedFrame && !NpcConversation.IsOpen;
        if (canClick && GUI.Button(close, GUIContent.none, GUIStyle.none)) { Close(); return; }

        var slots = Donatable(inventory, donated).ToList();
        Rect list = new(40, 112, width - 80, height - 190);
        if (slots.Count == 0)
            GameText.Draw(new Rect(list.x, list.y + 40, list.width, 40), "Trong túi không còn món nào bảo tàng còn thiếu.",
                GameText.Face.Small, centered: true);
        const float rowHeight = 64f;
        scroll = GUI.BeginScrollView(list, scroll, new Rect(0, 0, list.width - 20, slots.Count * rowHeight));
        for (int row = 0; row < slots.Count; row++)
        {
            var slot = inventory.GetSlot(slots[row]);
            Rect line = new(0, row * rowHeight, list.width - 20, rowHeight - 6);
            StardewUiAtlas.DrawTextureBox(line, StardewUiAtlas.MenuTiles, StardewUiAtlas.MenuBoxSourceRect,
                line.Contains(Event.current.mousePosition) ? new Color(1f, 0.95f, 0.8f) : Color.white, 1f, false);
            DrawIcon(slot.Data.GetIcon(), new Rect(line.x + 10, line.y + 5, 48, 48));
            bool artifact = MuseumPieces.IsArtifact(MuseumPieces.IndexOf(slot.Data.itemId));
            GameText.Draw(new Rect(line.x + 70, line.y + 6, line.width - 260, 30), slot.Data.displayName, GameText.Face.Small);
            GameText.Draw(new Rect(line.x + 70, line.y + 30, line.width - 260, 26), artifact ? "Cổ vật" : "Khoáng vật",
                GameText.Face.Small, new Color(0.45f, 0.3f, 0.2f));
            Rect give = new(line.xMax - 170, line.y + 10, 160, 38);
            StardewUiAtlas.DrawTextureBox(give, StardewUiAtlas.Cursors, new Rect(432, 439, 9, 9),
                give.Contains(Event.current.mousePosition) ? Color.yellow : Color.white, 4f, false);
            GameText.Draw(give, busy ? "..." : "Quyên góp", GameText.Face.Small, centered: true);
            if (canClick && GUI.Button(give, GUIContent.none, GUIStyle.none)) Donate(slots[row], slot.Data);
        }
        GUI.EndScrollView();

        if (!string.IsNullOrEmpty(notice))
            GameText.Draw(new Rect(40, height - 70, width - 80, 40), notice, GameText.Face.Small, centered: true);
    }

    private void Donate(int slot, ItemData item)
    {
        busy = true;
        notice = null;
        string name = item.displayName;
        online.DonateToMuseum(slot, item.itemId, error =>
        {
            busy = false;
            if (this == null) return;
            if (!string.IsNullOrEmpty(error))
            {
                notice = error;
                GameAudio.Play("cancel");
                return;
            }
            GameAudio.Play("newArtifact");
            int rewards = online.Snapshot?.museumRewardsPending?.Length ?? 0;
            notice = rewards > 0
                ? $"Đã quyên góp {name}! Có {rewards} phần thưởng đang chờ ở quầy Gunther."
                : $"Đã quyên góp {name}. Cảm ơn bạn!";
        });
    }

    private static void DrawIcon(Sprite sprite, Rect rect)
    {
        if (sprite == null || sprite.texture == null || Event.current.type != EventType.Repaint) return;
        Rect source = sprite.textureRect;
        Texture2D texture = sprite.texture;
        GUI.DrawTextureWithTexCoords(rect, texture, new Rect(source.x / texture.width, source.y / texture.height,
            source.width / texture.width, source.height / texture.height));
    }
}
