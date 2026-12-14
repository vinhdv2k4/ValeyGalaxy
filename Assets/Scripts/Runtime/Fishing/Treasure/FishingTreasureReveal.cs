using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Shows what came out of a fishing chest: the opening sound, a toast per stack that went into
/// the bag, and a notice for anything the full bag could not hold.
/// </summary>
internal static class FishingTreasureReveal
{
    internal static void Show(OnlineFishingTreasure treasure, OnlineGameState online)
    {
        if (treasure?.items == null || treasure.items.Length == 0 || online == null) return;
        GameAudio.Play("openChest");
        var leftBehind = new List<string>();
        foreach (var stack in treasure.items.Where(stack => stack != null && !string.IsNullOrEmpty(stack.itemId)))
        {
            ItemData item = online.ResolveItem(stack.itemId);
            if (stack.kept > 0 && item != null) HudToast.ShowItem(item, stack.kept);
            if (stack.amount > stack.kept)
                leftBehind.Add($"{item?.displayName ?? stack.itemId} x{stack.amount - stack.kept}");
        }
        if (leftBehind.Count > 0)
            NpcConversation.ShowNotice("Túi đầy, không mang theo được: " + string.Join(", ", leftBehind) + ".");
    }
}
