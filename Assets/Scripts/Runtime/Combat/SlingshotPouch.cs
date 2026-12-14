using System;
using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>
/// Túi đạn của chạc ná (Slingshot.attachments[0]) phía client: thả đạn lên ná để nạp, chuột phải
/// ná để tháo, cùng công thức sát thương và đạn nổ của bản gốc. Món nào làm đạn được do server
/// quyết định (snapshot.loadableAmmo).
/// </summary>
internal static class SlingshotPouch
{
    private const string ExplosiveAmmo = "object_441";
    // BasicProjectile.explodeOnImpact: GameLocation.explode bán kính 2 ô.
    internal const int ExplosionRadius = 2;

    /// <summary>
    /// Đạn đang nạp của người chơi trên máy này, cập nhật mỗi lần nhận snapshot; ô vật phẩm và
    /// tooltip đọc từ đây thay vì đi tìm đối tượng người chơi.
    /// </summary>
    internal static OnlineStack Loaded { get; private set; }
    internal static string LoadedName { get; private set; }

    internal static void Observe(OnlineGameSnapshot snapshot, Func<string, ItemData> resolve)
    {
        Loaded = snapshot?.LoadedAmmo;
        LoadedName = Loaded == null ? null : resolve?.Invoke(Loaded.itemId)?.displayName ?? Loaded.itemId;
    }

    internal static bool IsSlingshot(IReadOnlyItemSlot slot) => slot?.Data is SlingshotData && !slot.IsEmpty;

    /// <summary>Slingshot.attach: nạp chồng đồ đang cầm (ô <paramref name="fromSlot"/>) vào ná.</summary>
    internal static void Load(OnlineGameState online, int fromSlot, Action<string> done)
    {
        if (online == null) { done?.Invoke("Đăng nhập để nạp đạn."); return; }
        GameAudio.Play("button1");
        online.LoadSlingshot(fromSlot, error =>
        {
            if (string.IsNullOrEmpty(error)) GameAudio.Play("dwop");
            done?.Invoke(error);
        });
    }

    /// <summary>Chuột phải chạc ná: tháo đạn về túi đồ; chưa nạp thì báo tình trạng.</summary>
    internal static void Unload(OnlineGameState online, Action<string> done)
    {
        if (online?.Snapshot?.LoadedAmmo == null) { done?.Invoke(Describe()); return; }
        online.UnloadSlingshot(error =>
        {
            if (string.IsNullOrEmpty(error)) GameAudio.Play("coin");
            done?.Invoke(error);
        });
    }

    internal static string Describe() => Loaded == null
        ? "Chạc ná chưa nạp đạn. Thả đá, quặng, gỗ, trứng, trái cây hoặc rau củ lên chạc ná để nạp."
        : $"Đạn: {LoadedName} x{Loaded.amount}";

    internal static bool IsExplosive(string ammoId) => ammoId == ExplosiveAmmo;

    /// <summary>
    /// Slingshot.PerformFire: hệ số của ná x (sát thương đạn + ngẫu nhiên từ -nửa đến +sát thương+1),
    /// nhân thêm chỉ số tấn công của nhẫn (Ruby Ring, Iridium Band).
    /// </summary>
    internal static int ShotDamage(SlingshotData slingshot, string ammoId, float attackModifier)
    {
        int ammo = SlingshotData.AmmoDamage(ammoId);
        int multiplier = slingshot != null ? Mathf.Max(1, slingshot.damageMultiplier) : 1;
        return (int)(multiplier * (ammo + Random.Range(-(ammo / 2), ammo + 2)) * (1f + attackModifier));
    }
}
