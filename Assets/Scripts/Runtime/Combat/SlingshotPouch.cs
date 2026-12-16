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

    // Data/ObjectInformation category -5 (Egg): Large Egg, Egg, Brown Egg, Large Brown Egg, Void Egg,
    // Duck Egg, Dinosaur Egg, Ostrich Egg, Golden Egg.
    private static readonly System.Collections.Generic.HashSet<int> Eggs = new() { 174, 176, 180, 182, 305, 442, 107, 289, 928 };

    /// <summary>Slingshot.PerformFire: an egg splats ("slimedead"), explosive ammo goes "explosion", the rest "hammer".</summary>
    internal static string CollisionSound(string ammoId)
    {
        if (IsExplosive(ammoId)) return "explosion";
        return ObjectIndex(ammoId) is int index && Eggs.Contains(index) ? "slimedead" : "hammer";
    }

    /// <summary>
    /// Slingshot.PerformFire: the ores, coal, wood and stone fly as the pebble drawn next to them on the
    /// object sheet (ParentSheetIndex + 1); anything else as itself.
    /// </summary>
    internal static Sprite ProjectileSprite(string ammoId, Sprite fallback)
    {
        if (ObjectIndex(ammoId) is not int index) return fallback;
        if (index is 378 or 380 or 382 or 384 or 386 or 388 or 390) index++;
        Texture2D objects = Resources.Load<Texture2D>("Maps/springobjects");
        return objects != null ? AtlasSprites.Cell(objects, index) ?? fallback : fallback;
    }

    private static int? ObjectIndex(string ammoId) => ammoId switch
    {
        "copper_ore" => 378, "iron_ore" => 380, "coal" => 382, "gold_ore" => 384, "wood" => 388, "stone" => 390,
        _ when ammoId != null && ammoId.StartsWith("object_", StringComparison.Ordinal) &&
            int.TryParse(ammoId.Substring(7), out int n) => n,
        _ => null
    };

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
