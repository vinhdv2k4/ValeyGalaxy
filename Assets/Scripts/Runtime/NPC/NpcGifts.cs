using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// NPC.checkAction with an object in hand: it is offered to the villager (NPC.tryToReceiveActiveObject). The
/// server decides what happens; this shows the answer, the emote and the farmer's hand-over.
/// </summary>
internal static class NpcGifts
{
    private const string KrobusIntroduction =
        "Ơ... Ngươi không sợ ta sao? Ta là Krobus. Ta vẫn sống dưới này, tránh xa con người...";

    /// <summary>Offers the selected object to the villager aimed at; false when there is none to take it.</summary>
    internal static bool TryGive(Vector2? pointer, Vector3 standing, Vector2 facing, CharacterMotor player,
        PlayerInventory inventory, OnlineGameState online)
    {
        if (player == null || inventory == null || online == null) return false;
        InventorySlot selected = inventory.SelectedItem;
        if (!CanBeGiven(selected)) return false;
        // NPC.checkAction: no presents from the saddle.
        var rider = player.GetComponent<HorseRider>();
        if (rider != null && rider.Mounted) return false;

        NpcActor actor = NpcConversation.FindClosest(pointer, standing, facing);
        // Without a pointer only the tile in front counts (Farmer.GetGrabTile).
        if (actor != null && !pointer.HasValue &&
            ((Vector2)actor.transform.position - (Vector2)standing).sqrMagnitude > 1.6f * 1.6f) return false;
        // Counter keepers (Marlon, Gunther) take no gifts: their counter answers instead.
        if (actor != null && !actor.AcceptsGifts) return false;
        if (actor != null && actor.MumblesAsleep()) return true;
        string npc = actor != null ? actor.DisplayName : ShopPlacesView.ResidentAt(pointer, standing, facing);
        if (npc == null) return false;
        Transform body = actor != null ? actor.transform : ShopPlacesView.Resident(npc);
        if (body != null) player.FaceTowards((Vector2)body.position - (Vector2)standing);
        if (actor != null) actor.FaceTowards((Vector2)standing - (Vector2)actor.transform.position);

        // Pierre's Missing Stocklist goes back to him instead of being a gift.
        if (npc == "Pierre" && selected.itemData.itemId == "object_897")
        {
            online.GivePierreStocklist(error =>
            {
                if (!string.IsNullOrEmpty(error)) { NpcConversation.ShowNotice(error); return; }
                GameAudio.Play("give_gift");
                NpcConversation.ShowNotice("Pierre: \"Danh sách hàng của tôi! Cảm ơn nhé. Từ giờ tôi sẽ bán cả hạt giống trái mùa, giá cao hơn một chút.\"");
            });
            return true;
        }
        online.GiveNpcGift(npc, inventory.SelectedIndex, selected.itemData.itemId, (reaction, error) =>
        {
            if (!string.IsNullOrEmpty(error)) { NpcConversation.ShowNotice(error); return; }
            // NPC.receiveGift: the sound and the farmer handing it over (grabDown/Right/Up/Left) are only for a
            // gift; bouquets and the pendant have neither.
            if (reaction == null || reaction.kind != "answer")
            {
                GameAudio.Play("give_gift");
                if (player != null) player.GetComponent<PlayerAnimationController>()?.Play(FarmerAnimationAction.Grab);
            }
            ShowReaction(npc, actor, body, reaction);
        });
        return true;
    }

    /// <summary>Object.canBeGivenAsGift: objects only, and not the Horse Flute (nor this game's keepsakes).</summary>
    private static bool CanBeGiven(InventorySlot item)
    {
        string id = item?.itemData?.itemId;
        if (id == null || item.amount < 1 || PlayerAppearance.IsTool(item) || id == "object_911" ||
            EquipmentSlots.RingIndex(id) != 0 || GrandpaStory.ResolveKeepsake(id) != null) return false;
        foreach (string prefix in NotObjects)
            if (id.StartsWith(prefix, StringComparison.Ordinal)) return false;
        return true;
    }

    private static readonly string[] NotObjects =
        { "big_craftable_", "furniture_", "weapon_", "tool_", "boot_", "hat_", "shirt_", "pants_", "trinket_" };

    private static void ShowReaction(string npc, NpcActor actor, Transform body, OnlineGiftReaction reaction)
    {
        if (string.IsNullOrWhiteSpace(reaction?.line))
        {
            NpcConversation.ShowNotice(NpcNames.Of(npc) + " đã nhận quà.");
            return;
        }
        var farmer = StartupSession.Farmer;
        List<NpcDialoguePage> pages = NpcDialogue.Parse(reaction.line, farmer?.name ?? "farmer",
            farmer == null || farmer.gender != 1);
        if (pages.Count == 0) pages.Add(new NpcDialoguePage("...", 0));
        if (actor != null) NpcConversation.ShowVillager(actor, pages);
        else NpcConversation.ShowPages(npc, pages);
        // Character.doEmote: the heart (20) for a loved gift or a bouquet, the angry face (12) for a hated one.
        if (reaction.emote > 0 && body != null) NpcEmote.Play(body, reaction.emote);
        if (!string.IsNullOrEmpty(reaction.notice)) HudToast.Show(NpcNames.Localize(reaction.notice), null);
    }

    /// <summary>
    /// Krobus and the Dwarf stand at their shops: speaking to them counts as the day's talk. Returns true when
    /// Krobus introduces himself, which the first meeting does instead of opening his shop.
    /// </summary>
    internal static bool Greet(string npc, OnlineGameState online)
    {
        if (online == null || online.Snapshot == null) return false;
        var friendship = online.GetNpcFriendship(npc);
        if (friendship == null || !friendship.talkedToday) online.RecordTalk(npc);
        if (npc != "Krobus" || friendship != null || !online.FriendshipsLoaded) return false;
        NpcConversation.ShowPages(npc, new List<NpcDialoguePage> { new(KrobusIntroduction, 0) });
        return true;
    }
}
