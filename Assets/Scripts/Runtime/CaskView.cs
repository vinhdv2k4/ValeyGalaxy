using UnityEngine;

/// <summary>
/// Casks (Cask.cs): wine, beer, pale ale, mead, cheese and goat cheese age in the cellar; the
/// quality star is drawn on the cask; iridium is taken with the action button, earlier with a
/// pickaxe or axe at the quality reached.
/// </summary>
internal static class CaskView
{
    internal const string CaskId = "big_craftable_163";
    private static bool pending;
    // A request cut off by a scene change (back to the title) never answers: start each scene unblocked.
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPendingOnSceneLoad() =>
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (_, _) => pending = false;

    /// <summary>Cask.GetAgingMultiplierForItem (the server holds the real rule).</summary>
    internal static bool CanAge(string itemId)
    {
        if (string.IsNullOrEmpty(itemId)) return false;
        string id = ItemQuality.BaseId(itemId);
        int hash = id.IndexOf('#');
        if (hash > 0) id = id.Substring(0, hash);
        return id is "object_303" or "object_346" or "object_348" or "object_424" or "object_426" or "object_459";
    }

    /// <summary>Cask.draw: the held item's quality star over the cask (Cursors 338/346, 400 or 346, 392).</summary>
    internal static void Decorate(SpriteRenderer body, OnlinePlacedObject item)
    {
        if (body == null || item?.itemId != CaskId || string.IsNullOrEmpty(item.output)) return;
        Rect? source = ItemQuality.StarSource(item.output);
        Texture2D cursors = StardewUiAtlas.Cursors;
        if (source == null || cursors == null) return;
        var star = new GameObject("Cask quality");
        star.transform.SetParent(body.transform, false);
        star.transform.localPosition = new Vector3(0.5f, 0.75f, 0f);
        var renderer = star.AddComponent<SpriteRenderer>();
        renderer.sprite = AtlasSprites.FromTop(cursors, (int)source.Value.x, (int)source.Value.y, 8, 8,
            new Vector2(0.5f, 0.5f), 32f);
        renderer.sortingOrder = body.sortingOrder + 1;
    }

    /// <summary>Action button on a cask.</summary>
    internal static bool Use(OnlineGameState online, OnlinePlacedObject cask, InventorySlot selected)
    {
        if (online == null || cask == null || pending) return true;
        string name = online.ResolveItem(cask.output)?.displayName;
        if (!string.IsNullOrEmpty(cask.output))
        {
            if (ItemQuality.Of(cask.output) == 4) Send(online.TakeFromCask, cask.id, null, "coin");
            else NpcConversation.ShowNotice($"{name} đang được ủ ({QualityName(ItemQuality.Of(cask.output))}).");
            return true;
        }
        string held = selected?.amount > 0 ? selected.itemData?.itemId : null;
        if (!CanAge(held))
        {
            NpcConversation.ShowNotice(held == null ? "Hãy cầm rượu, bia hoặc phô mai để ủ trong thùng." :
                $"Thùng ủ không nhận {selected.itemData.displayName}.");
            return true;
        }
        if (cask.location != "Cellar")
        {
            NpcConversation.ShowNotice("Thùng chỉ ủ được trong hầm rượu.");
            return true;
        }
        if (ItemQuality.Of(held) >= 4)
        {
            NpcConversation.ShowNotice("Vật phẩm này đã đạt chất lượng cao nhất.");
            return true;
        }
        Send(online.FillCask, cask.id, held, "Ship", "bubbles");
        return true;
    }

    /// <summary>Cask.performToolAction: a pickaxe or axe knocks out what the cask holds.</summary>
    internal static bool TryKnockOut(OnlineGameState online, OnlinePlacedObject cask, Vector3 at, Vector2 standing)
    {
        if (online == null || cask?.itemId != CaskId || string.IsNullOrEmpty(cask.output)) return false;
        if (pending) return true;
        GameAudio.Play("woodWhack");
        ItemData item = online.ResolveItem(cask.output);
        pending = true;
        online.TakeFromCask(cask.id, null, error =>
        {
            pending = false;
            if (error != null) NpcConversation.ShowNotice(error);
            else if (item != null)
                WorldItemDrop.Spawn(item, 1, at, (standing - (Vector2)at).normalized, alreadyGranted: true);
        });
        return true;
    }

    private static string QualityName(int quality) => quality switch
    {
        1 => "chất lượng bạc",
        2 => "chất lượng vàng",
        _ => "chất lượng thường"
    };

    private static void Send(System.Action<string, string, System.Action<string>> action, string id, string itemId,
        params string[] sounds)
    {
        pending = true;
        action(id, itemId, error =>
        {
            pending = false;
            if (error != null) NpcConversation.ShowNotice(error);
            else foreach (string sound in sounds) GameAudio.Play(sound);
        });
    }
}
