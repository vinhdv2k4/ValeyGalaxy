using System;
using UnityEngine;

/// <summary>
/// The action button on machines (Object.checkForAction, then Object.performObjectDropInAction with the held
/// item). MachineRules says whether a click does anything; the server decides everything that comes of it.
/// </summary>
internal sealed partial class PlacedObjectsView
{
    /// <returns>False when the game would do nothing, so the click goes on (eating what is held, say).</returns>
    private static bool UseMachine(OnlineGameState online, GameLocation map, OnlinePlacedObject placed, InventorySlot selected,
        PlayerInventory inventory)
    {
        if (FarmPestView.TryScarecrow(online.Snapshot, placed) || TryToggleBrazier(online, placed)) return true;
        bool holds = !string.IsNullOrEmpty(placed.output);
        bool ready = holds && Now(online.Snapshot) >= placed.readyAt;
        string held = selected?.amount > 0 ? selected.itemData?.itemId : null;
        Vector3 corner = map.TileCenter(placed.x, placed.y) + new Vector3(-0.5f, 0.5f, 0f);
        int machine = CraftableIndex(placed.itemId);

        // Fairy Dust finishes whatever a machine or a cask is doing; a finished one is emptied first.
        if (holds && !ready && held != null && ItemCatalogInfo.ObjectOf(held).Index == MachineRules.FairyDust)
        {
            SendMachine(online.LoadMachine, placed.id, held, () =>
            {
                GameAudio.Play("yoba");
                MachineEffects.Sprinkles(corner);
            });
            return true;
        }
        if (placed.itemId is WorkbenchId or CookoutFireId)
        {
            FarmhouseKitchen.OpenStation(online, placed.itemId == CookoutFireId, placed.id);
            return true;
        }
        if (placed.itemId == MiniFridgeId)
        {
            if (requestPending) return true;
            requestPending = true;
            online.OpenMiniFridge(placed.id, error =>
            {
                requestPending = false;
                if (error != null) HudToast.ShowError(error);
            });
            return true;
        }
        if (placed.itemId == CaskView.CaskId) return CaskView.Use(online, placed, selected, corner);
        if (CoopEquipmentView.Handles(placed.itemId)) return CoopEquipmentView.Use(online, placed, selected);
        if (ready)
        {
            SendMachine(online.CollectFromMachine, placed.id, null, () => GameAudio.Play("coin"));
            return true;
        }
        if (held == null || !MachineRules.TakesItems(machine) || !string.IsNullOrEmpty(placed.variant)) return false;
        MachineInput input = InputOf(selected, inventory);
        if (input.Index < 0) return false;
        // A busy machine takes nothing; only the Crystalarium changes to another gem.
        if (holds && (machine != MachineRules.Crystalarium || ItemCatalogInfo.ObjectOf(placed.output).Index == input.Index))
            return false;
        MachineRefusal refusal = MachineRules.Check(machine, input, out _);
        if (refusal != MachineRefusal.None)
        {
            string message = MachineRules.Message(refusal);
            if (message == null) return false;
            HudToast.ShowError(message);
            return true;
        }
        SendMachine(online.LoadMachine, placed.id, held, () =>
        {
            if (machine == MachineRules.WoodChipper) Chipping[placed.id] = (Time.time + 1.8f, held);
            MachineEffects.Loaded(machine, input.Index, input.Category, corner);
        });
        return true;
    }

    /// <summary>The held stack as MachineRules wants it; whether a thing can be taken apart only the server knows.</summary>
    private static MachineInput InputOf(InventorySlot held, PlayerInventory inventory)
    {
        string id = held.itemData.itemId;
        int craftable = CraftableIndex(id);
        // A ring is no Object: no machine looks at it.
        var (index, category) = craftable >= 0 ? (craftable, 0)
            : id.StartsWith("ring_", StringComparison.Ordinal) ? (-1, 0) : ItemCatalogInfo.ObjectOf(id);
        int coal = 0;
        for (int i = 0; inventory != null && i < inventory.TotalCapacity; i++)
            if (inventory.GetSlot(i) is InventorySlot slot && slot.amount > 0 && slot.itemData != null &&
                slot.itemData.itemId == "coal") coal += slot.amount;
        string baseId = ItemQuality.BaseId(id);
        int hash = baseId.IndexOf('#');
        return new MachineInput
        {
            Index = index, Category = category, Quality = ItemQuality.Of(id), Stack = held.amount, Coal = coal,
            PreservedFrom = hash > 0 ? ItemCatalogInfo.ObjectOf(baseId.Substring(hash + 1)).Index : -1,
            BigCraftable = craftable >= 0, Deconstructs = true
        };
    }

    /// <summary>Errors (a full bag, nothing to take apart) are red messages here: Game1.showRedMessage.</summary>
    private static void SendMachine(Action<string, string, Action<string>> call, string objectId, string itemId, Action done)
    {
        if (requestPending) return;
        requestPending = true;
        call(objectId, itemId, error =>
        {
            requestPending = false;
            if (error != null) HudToast.ShowError(error);
            else done();
        });
    }

    /// <summary>Object.placementAction: what each thing sounds like as it is put down.</summary>
    private static string PlacementSound(string itemId) => itemId switch
    {
        CaskView.CaskId or "big_craftable_211" or "big_craftable_209" or "big_craftable_214" or MiniFridgeId => "hammer",
        CookoutKitId => "fireball",
        "big_craftable_105" or "big_craftable_264" or "big_craftable_165" or WorkbenchId => "axe",
        "object_322" or "object_298" or "object_325" => "axe",
        "object_324" => "hammer",
        "object_328" or "object_331" => "axchop",
        "object_329" or "object_333" or "object_293" or "object_401" => "thudStep",
        "object_407" => "dirtyHit",
        "object_409" or "object_411" or "object_415" or "object_840" or "object_841" or "object_323" => "stoneStep",
        _ => "woodyStep"
    };
}
