using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed partial class NpcShop
{
    private enum BlacksmithMode { Store, Upgrade, Collect }

    private static readonly PlayerItemKind[] UpgradeOrder =
        { PlayerItemKind.Axe, PlayerItemKind.WateringCan, PlayerItemKind.Pickaxe, PlayerItemKind.Hoe };
    private const int UpgradeBarCount = 5;
    private const int FirstUpgradeBar = 334;

    private readonly List<(int Slot, ToolData Tool, ItemData Upgrade)> upgradeOffers = new();
    private BlacksmithMode blacksmithMode;
    private int serviceOpenedFrame;
    private int serviceSelection;

    private static bool OpenCounter(NpcActor actor, PlayerInventory playerInventory)
    {
        if (actor.DisplayName is "Marnie" or "Robin") return OpenRanchCounter(actor, playerInventory);
        if (actor.DisplayName == "Marlon") return OpenGuildCounter(actor, playerInventory);
        if (actor.DisplayName != "Clint") return Open(actor.DisplayName, actor, playerInventory, false);
        if (IsOpen || NpcConversation.IsOpen || playerInventory == null) return false;

        var online = playerInventory.GetComponent<OnlineGameState>();
        var state = online?.Snapshot;
        if (state == null)
        {
            NpcConversation.ShowServiceNotice(actor, "Đăng nhập để sử dụng dịch vụ của thợ rèn.");
            return true;
        }

        var order = state.ActiveToolUpgrade;
        if (order != null)
        {
            if (state.gameDay < order.readyDay)
            {
                NpcConversation.ShowServiceNotice(actor, $"Tôi vẫn đang nâng cấp công cụ của bạn. Hãy quay lại ngày {order.readyDay}.");
                return true;
            }
            if (order.itemId.EndsWith("TrashCan", StringComparison.Ordinal))
            {
                if (Open("Clint", actor, playerInventory, false, BlacksmithMode.Collect))
                    instance.CollectTrashCan(online);
                return true;
            }
            var tool = online.ResolveItem(order.itemId);
            if (tool == null || !playerInventory.CanAccept(tool))
            {
                NpcConversation.ShowServiceNotice(actor, "Công cụ của bạn đã xong. Hãy chừa một ô trống trong túi.");
                return true;
            }
            if (Open("Clint", actor, playerInventory, false, BlacksmithMode.Collect))
                instance.CollectUpgrade(online, tool);
            return true;
        }

        var choices = new List<(string Label, Action Choose)>
        {
            ("Cửa hàng", () => Open("Clint", actor, playerInventory, false)),
            ("Nâng cấp công cụ", () => Open("Clint", actor, playerInventory, false, BlacksmithMode.Upgrade))
        };
        for (int slot = 0; slot < playerInventory.UnlockedSlots; slot++)
        {
            if (!HasGeode(playerInventory, slot)) continue;
            choices.Add(("Đập geode", () => GeodeMenu.Open(online)));
            break;
        }
        choices.Add(("Rời đi", () => { }));
        NpcConversation.ShowServiceChoices(choices);
        return true;
    }

    private void ResetBlacksmithMode(BlacksmithMode mode)
    {
        blacksmithMode = mode;
        serviceOpenedFrame = Time.frameCount;
        serviceSelection = 0;
        upgradeOffers.Clear();
        if (mode == BlacksmithMode.Upgrade) BuildUpgradeOffers();
    }

    private void BuildUpgradeOffers()
    {
        foreach (var kind in UpgradeOrder)
        {
            for (int slot = 0; slot < inventory.UnlockedSlots; slot++)
            {
                if (inventory.GetSlot(slot)?.Data is not ToolData tool || tool.kind != kind ||
                    tool.upgradeLevel is < 0 or >= 4) continue;
                string suffix = kind == PlayerItemKind.WateringCan ? "WateringCan" : kind.ToString();
                var next = ResolveUpgradedTool($"tool_{ToolUpgradeTiers[tool.upgradeLevel]}{suffix}");
                if (next != null) upgradeOffers.Add((slot, tool, next));
                break;
            }
        }
    }

    private void UpdateBlacksmith()
    {
        if (purchasePending || Time.frameCount == serviceOpenedFrame) return;
        var key = Keyboard.current;
        var pad = Gamepad.current;
        if (key?.escapeKey.wasPressedThisFrame == true || pad?.buttonEast.wasPressedThisFrame == true)
        {
            Close();
            return;
        }
        bool up = key?.upArrowKey.wasPressedThisFrame == true || pad?.dpad.up.wasPressedThisFrame == true;
        bool down = key?.downArrowKey.wasPressedThisFrame == true || pad?.dpad.down.wasPressedThisFrame == true;
        bool confirm = key?.enterKey.wasPressedThisFrame == true || pad?.buttonSouth.wasPressedThisFrame == true;
        if (blacksmithMode == BlacksmithMode.Upgrade && upgradeOffers.Count > 0)
        {
            if (up || down)
                serviceSelection = (serviceSelection + (up ? -1 : 1) + upgradeOffers.Count) % upgradeOffers.Count;
            if (confirm) OrderToolUpgrade(serviceSelection);
        }
    }

    private void DrawBlacksmith(Rect panel)
    {
        var cursors = StardewUiAtlas.Cursors;
        var font = StardewUiAtlas.FontBold;
        if (blacksmithMode == BlacksmithMode.Collect)
        {
            Rect message = new(242f, 274f, 548f, 96f);
            StardewUiAtlas.DrawTextureBox(message, cursors, ShopFrame, Color.white);
            GameText.Draw(new Rect(274f, 304f, 484f, 50f), "Clint đang lấy công cụ của bạn...", GameText.Face.Dialogue);
            return;
        }

        StardewUiAtlas.DrawTextureBox(new Rect(0f, 0f, panel.width, 444f), cursors, ShopFrame, Color.white);
        Rect close = new(panel.width - 36f, -8f, 48f, 48f);
        StardewUiAtlas.DrawCursorsSprite(close, StardewUiAtlas.UpperRightCloseButtonRect,
            purchasePending ? new Color(1f, 1f, 1f, .4f) : Color.white);
        if (!purchasePending && InvisibleButton(close)) { Close(); return; }

        DrawUpgradeOffers(panel, cursors, font);
    }

    private void DrawUpgradeOffers(Rect panel, Texture2D cursors, Texture2D font)
    {
        int trashLevel = inventory.GetComponent<OnlineGameState>()?.Snapshot?.trashCanLevel ?? 4;
        // Rows end above the hint line (y 386): five rows (four tools and the trash can) are packed closer.
        int rowCount = upgradeOffers.Count + (trashLevel < 4 ? 1 : 0);
        float step = rowCount > 4 ? 65f : 78f, dy = (step - 78f) / 2f;
        for (int index = 0; index < upgradeOffers.Count; index++)
        {
            var offer = upgradeOffers[index];
            int tier = offer.Tool.upgradeLevel;
            Rect row = new(24f, 57f + index * step, panel.width - 48f, step - 4f);
            bool hover = row.Contains(Event.current.mousePosition);
            StardewUiAtlas.DrawTextureBox(row, cursors, StockRow,
                hover || index == serviceSelection ? new Color(1f, .92f, .72f) : Color.white, 4f, false);
            Sprite icon = offer.Upgrade.GetIcon();
            if (icon != null) DrawIcon(new Rect(row.x + 22f, row.y + dy + 10f, 52f, 52f), icon);
            DrawText(font, new Rect(row.x + 92f, row.y + dy + 13f, 434f, 40f), offer.Upgrade.displayName, 2.5f);
            springObjectsTexture ??= Resources.Load<Texture2D>("Maps/springobjects");
            if (springObjectsTexture != null)
            {
                int tile = FirstUpgradeBar + tier;
                int columns = springObjectsTexture.width / 16;
                DrawBlacksmithAtlas(springObjectsTexture, new Rect(row.x + 667f, row.y + dy + 15f, 44f, 44f),
                    new Rect(tile % columns * 16, tile / columns * 16, 16f, 16f));
            }
            DrawText(font, new Rect(row.x + 715f, row.y + dy + 21f, 64f, 40f), UpgradeBarCount.ToString(), 2.3f);
            DrawText(font, new Rect(row.xMax - 178f, row.y + dy + 21f, 120f, 40f),
                ToolUpgradePrices[tier].ToString(), 2.3f);
            StardewUiAtlas.DrawCursorsSprite(new Rect(row.xMax - 49f, row.y + dy + 20f, 27f, 30f), GoldIcon);
            if (!purchasePending && InvisibleButton(row))
            {
                serviceSelection = index;
                OrderToolUpgrade(index);
                return;
            }
        }
        if (trashLevel < 4)
        {
            Rect row = new(24f, 57f + upgradeOffers.Count * step, panel.width - 48f, step - 4f);
            bool hover = row.Contains(Event.current.mousePosition);
            StardewUiAtlas.DrawTextureBox(row, cursors, StockRow, hover ? new Color(1f, .92f, .72f) : Color.white, 4f, false);
            StardewUiAtlas.DrawCursorsSprite(new Rect(row.x + 30f, row.y + dy + 8f, 36f, 52f), StardewUiAtlas.TrashCanBody(trashLevel + 1));
            DrawText(font, new Rect(row.x + 92f, row.y + dy + 13f, 434f, 40f), TrashCanNames[trashLevel], 2.5f);
            springObjectsTexture ??= Resources.Load<Texture2D>("Maps/springobjects");
            if (springObjectsTexture != null)
            {
                int tile = FirstUpgradeBar + trashLevel;
                int columns = springObjectsTexture.width / 16;
                DrawBlacksmithAtlas(springObjectsTexture, new Rect(row.x + 667f, row.y + dy + 15f, 44f, 44f),
                    new Rect(tile % columns * 16, tile / columns * 16, 16f, 16f));
            }
            DrawText(font, new Rect(row.x + 715f, row.y + dy + 21f, 64f, 40f), UpgradeBarCount.ToString(), 2.3f);
            DrawText(font, new Rect(row.xMax - 178f, row.y + dy + 21f, 120f, 40f), TrashCanPrices[trashLevel].ToString(), 2.3f);
            StardewUiAtlas.DrawCursorsSprite(new Rect(row.xMax - 49f, row.y + dy + 20f, 27f, 30f), GoldIcon);
            if (!purchasePending && InvisibleButton(row)) { OrderTrashCan(trashLevel); return; }
        }
        DrawText(font, new Rect(34f, 20f, 884f, 32f), "Nâng cấp công cụ", 2.25f);
        string message = feedback.Length > 0 ? feedback : upgradeOffers.Count == 0
            ? "Bạn chưa có công cụ có thể nâng cấp." : "Chọn công cụ để giao cho Clint.";
        StardewUiAtlas.DrawMoneyBox(new Vector2(-36f, panel.height - 196f), GetCurrentFunds());
        GameText.Draw(new Rect(34f, 386f, panel.width - 70f, 46f), message, GameText.Face.Dialogue);
        DrawInventory(panel, cursors);
    }

    private static readonly int[] TrashCanPrices = { 1000, 2500, 5000, 12500 };
    private static readonly string[] TrashCanNames =
        { "Thùng rác đồng", "Thùng rác thép", "Thùng rác vàng", "Thùng rác iridium" };

    /// <summary>Trash can upgrades: each level gives back 15% more of a discarded item's price.</summary>
    private void OrderTrashCan(int level)
    {
        var online = inventory.GetComponent<OnlineGameState>();
        if (online?.Snapshot == null || purchasePending) return;
        if (online.Snapshot.money < TrashCanPrices[level]) { feedback = $"Bạn cần {TrashCanPrices[level]}g."; return; }
        purchasePending = true;
        int version = openingVersion;
        online.UpgradeTool(-1, "trash_can", false, error =>
        {
            if (!IsOpen || openingVersion != version) return;
            purchasePending = false;
            if (error != null) { feedback = error; return; }
            var actor = keeper;
            Close();
            NpcConversation.ShowServiceNotice(actor, "Tôi sẽ nâng cấp thùng rác cho bạn. Hãy quay lại sau hai ngày.");
            // Tool.actionWhenPurchased: Game1.playSound("parry").
            GameAudio.Play("parry");
        });
    }

    private void CollectTrashCan(OnlineGameState online)
    {
        purchasePending = true;
        int version = openingVersion;
        online.UpgradeTool(-1, null, true, error =>
        {
            if (!IsOpen || openingVersion != version) return;
            var actor = keeper;
            Close();
            NpcConversation.ShowServiceNotice(actor, error ?? "Thùng rác của bạn đã được nâng cấp. Đồ bỏ đi giờ được hoàn lại một phần tiền.");
        });
    }

    private void OrderToolUpgrade(int offerIndex)
    {
        var online = inventory.GetComponent<OnlineGameState>();
        if (online?.Snapshot == null || purchasePending) return;
        var offer = upgradeOffers[offerIndex];
        int tier = offer.Tool.upgradeLevel;
        if (online.Snapshot.money < ToolUpgradePrices[tier])
        {
            feedback = $"Bạn cần {ToolUpgradePrices[tier]}g.";
            return;
        }
        string bar = "object_" + (FirstUpgradeBar + tier);
        int bars = 0;
        foreach (var entry in online.Snapshot.inventory ?? Array.Empty<OnlineStack>())
            if (entry != null && entry.itemId == bar) bars += entry.amount;
        if (bars < UpgradeBarCount) { feedback = "Bạn cần đủ 5 thỏi cùng loại."; return; }
        purchasePending = true;
        int version = openingVersion;
        online.UpgradeTool(offer.Slot, offer.Tool.itemId, false, error =>
        {
            if (!IsOpen || openingVersion != version) return;
            purchasePending = false;
            if (error != null) { feedback = error; return; }
            var actor = keeper;
            Close();
            NpcConversation.ShowServiceNotice(actor, "Tôi sẽ nâng cấp công cụ cho bạn. Hãy quay lại sau hai ngày.");
            // Tool.actionWhenPurchased: Game1.playSound("parry").
            GameAudio.Play("parry");
        });
    }

    private void CollectUpgrade(OnlineGameState online, ItemData tool)
    {
        purchasePending = true;
        int version = openingVersion;
        online.UpgradeTool(-1, null, true, error =>
        {
            if (!IsOpen || openingVersion != version) return;
            var actor = keeper;
            var player = inventory.GetComponent<NetworkPlayerController>();
            Close();
            if (error != null)
            {
                bool notReady = ApiErrorCodes.Is(error, ApiErrorCodes.ToolNotReady);
                if (notReady) online.Reload();
                NpcConversation.ShowServiceNotice(actor, notReady
                    ? "Chưa có công cụ nào sẵn sàng để nhận." : error);
                return;
            }
            string message = $"Đã nhận {tool.displayName} sau khi nâng cấp.";
            if (player != null) player.PresentReward(tool.GetIcon(), message);
            else NpcConversation.ShowServiceNotice(actor, message);
        });
    }

    private static bool HasGeode(PlayerInventory inventory, int slot) =>
        inventory.GetSlot(slot) is InventorySlot { IsEmpty: false } item && GeodeMenu.IsGeode(item.itemData?.itemId);

    private static void DrawBlacksmithAtlas(Texture2D atlas, Rect bounds, Rect source)
    {
        if (atlas != null)
            GUI.DrawTextureWithTexCoords(bounds, atlas, StardewUiAtlas.ToUv(source, atlas.width, atlas.height));
    }
}
