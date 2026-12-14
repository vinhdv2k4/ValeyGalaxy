/// <summary>Crystalarium and Lightning Rod use (Object.checkForAction / performObjectDropInAction).</summary>
internal sealed partial class PlacedObjectsView
{
    private const string CrystalariumId = "big_craftable_21";
    private const string LightningRodId = "big_craftable_9";

    private static bool UseMachinesA(OnlineGameState online, OnlinePlacedObject placed, InventorySlot selected)
    {
        if (placed.itemId is not (CrystalariumId or LightningRodId)) return false;
        bool hasOutput = !string.IsNullOrEmpty(placed.output);
        long now = Now(online.Snapshot);
        // A finished copy (or a charged rod's battery) is collected before anything else.
        if (hasOutput && now >= placed.readyAt)
        {
            Send(online.CollectFromMachine, placed.id, null, "coin");
            return true;
        }
        if (placed.itemId == LightningRodId)
        {
            NpcConversation.ShowNotice(hasOutput ? "Cột thu lôi đã tích điện, sáng mai sẽ có pin." :
                "Cột thu lôi đang chờ sét đánh trong ngày giông bão.");
            return true;
        }
        string held = selected?.amount > 0 ? selected.itemData?.itemId : null;
        if (held != null && ItemQuality.BaseId(held) != placed.output)
        {
            // The server checks that it is a gem or mineral (not a Prismatic Shard).
            Send(online.LoadMachine, placed.id, held, "select");
            return true;
        }
        if (hasOutput)
        {
            long left = placed.readyAt - now;
            string remaining = left >= 1440 ? $"{left / 1440} ngày {left % 1440 / 60} giờ" : $"{left / 60} giờ {left % 60} phút";
            NpcConversation.ShowNotice($"{online.ResolveItem(placed.output)?.displayName}: còn khoảng {remaining}.");
        }
        else NpcConversation.ShowNotice("Hãy cầm một viên đá quý hoặc khoáng sản rồi bỏ vào máy.");
        return true;
    }
}
