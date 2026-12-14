using System;
using UnityEngine;

/// <summary>
/// The admin panel's "Nông trại" tab: shortcuts to test the farm features (pet, farm cave, house
/// upgrade, fruit trees, giant crops, crows, scarecrows, Rarecrow Society) without waiting for days
/// or for luck. Each button goes through /api/admin/farm or /api/admin/item.
/// </summary>
internal sealed partial class AdminPanel
{
    private string petPointsText = "1000";

    private void DrawFarm()
    {
        var milestones = online.Snapshot?.milestones;

        Section("Thú cưng" + (string.IsNullOrEmpty(milestones?.pet) ? " (chưa nuôi)" :
            $" ({milestones.pet}, {milestones.petName}, {milestones.petFriendship}/1000)"));
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Nuôi mèo ngay")) Farm("pet", "Đã có mèo (bỏ qua sự kiện).", name: "cat");
        if (GUILayout.Button("Nuôi chó ngay")) Farm("pet", "Đã có chó (bỏ qua sự kiện).", name: "dog");
        if (GUILayout.Button("Xoá thú cưng")) Farm("pet_reset", "Đã xoá thú cưng; sự kiện Marnie sẽ phát lại khi đủ điều kiện.");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        GUILayout.Label("Điểm thân thiết (0-1000):", GUILayout.Width(170f));
        petPointsText = GUILayout.TextField(petPointsText, GUILayout.Width(60f));
        if (GUILayout.Button("Đặt") && int.TryParse(petPointsText, out int petPoints))
            Farm("pet_friendship", $"Thú cưng: {petPoints} điểm, hôm nay nựng lại được.", points: petPoints);
        GUILayout.EndHorizontal();
        GUILayout.Label("Thử: mưa hoặc sau 20h thú cưng ở trong nhà; tưới bát nước (53,7) rồi ngủ để +6.");

        Section("Hang trang trại" + (string.IsNullOrEmpty(milestones?.cave) ? " (chưa chọn)" : $" ({milestones.cave})"));
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Hang nấm")) Farm("cave", "Hang nấm: 6 hộp đã mọc nấm.", name: "mushrooms");
        if (GUILayout.Button("Hang dơi")) Farm("cave", "Hang dơi: trái cây buổi sáng đã rơi.", name: "bats");
        if (GUILayout.Button("Thêm 1 buổi sáng")) Farm("cave_morning", "Đã chạy thêm một buổi sáng trong hang.");
        if (GUILayout.Button("Xoá")) Farm("cave_reset", "Đã xoá lựa chọn hang; sự kiện Demetrius sẽ phát lại.");
        GUILayout.EndHorizontal();

        Section("Nhà");
        if (GUILayout.Button("Nâng cấp nhà thêm 1 cấp ngay (tối đa 3, game tải lại)"))
        {
            PlayerSessionKeeper.Active?.SaveNow();
            RunAndReload("farm", new StartupApiClient.AdminBody { id = "house_upgrade" }, saveSpotFirst: true, returnsSnapshot: true);
        }

        Section("Cây ăn quả");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Cho 6 loại cây giống"))
            GiveItems("Đã thêm cây giống.", "cherry_sapling", "apricot_sapling", "orange_sapling", "peach_sapling",
                "pomegranate_sapling", "apple_sapling");
        if (GUILayout.Button("Cho bom")) GiveItems("Đã thêm bom các loại.", "object_286", "object_287", "object_288");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Tất cả cây lớn ngay")) Farm("trees_mature", "Mọi cây đã trưởng thành, mỗi cây 3 quả.");
        if (GUILayout.Button("+1 năm tuổi")) Farm("trees_year", "Mọi cây già thêm 1 năm (bạc → vàng → iridium).");
        if (GUILayout.Button("Sét đánh")) Farm("trees_lightning", "Mọi cây bị sét: ra than 4 ngày, màu xám.");
        GUILayout.EndHorizontal();

        Section("Cây trồng, cây khổng lồ, quạ");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Cho hạt súp lơ/dưa/bí"))
            GiveItems("Đã thêm hạt giống.", "seeds_cauliflower", "seeds_melon", "seeds_pumpkin");
        if (GUILayout.Button("Mọi cây chín ngay")) Farm("crops_ripe", "Mọi cây trồng trên nông trại đã chín.");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Gộp ô 3x3 chín → khổng lồ"))
            Farm("giant_form", "Đã gộp các ô 3x3 chín thành cây khổng lồ.");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        GUILayout.Label("Đặt cây khổng lồ ở chỗ đứng:", GUILayout.Width(180f));
        foreach (var (label, kind) in new[] { ("Súp lơ", "cauliflower"), ("Dưa", "melon"), ("Bí", "pumpkin") })
            if (GUILayout.Button(label) && FarmerTile(out Vector2Int tile))
                Farm("giant_here", "Đã đặt cây khổng lồ " + label.ToLowerInvariant() + ".", name: kind, x: tile.x, y: tile.y);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Quạ đến ngay")) Farm("crows", "Quạ đã đến (cần ≥16 cây; bù nhìn vẫn chặn).");
        if (GUILayout.Button("Cho bù nhìn"))
            GiveItems("Đã thêm Scarecrow và Deluxe Scarecrow.", "big_craftable_8", "big_craftable_167");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Cho đủ 8 Rarecrow"))
            GiveItems("Đã thêm 8 Rarecrow.", "big_craftable_110", "big_craftable_113", "big_craftable_126",
                "big_craftable_136", "big_craftable_137", "big_craftable_138", "big_craftable_139", "big_craftable_140");
        if (GUILayout.Button("Thư Hội Bù Nhìn Hiếm")) Farm("rarecrow_letter", "Thư đã vào hộp thư.");
        GUILayout.EndHorizontal();

        Section("Bí mật (sự kiện đêm, thùng rác, tượng)");
        GUILayout.BeginHorizontal();
        foreach (var (label, kind) in new[] { ("Tiên", "fairy"), ("Phù thủy", "witch"), ("Thiên thạch", "meteorite"),
                     ("Cú đá", "owl"), ("Capsule", "capsule") })
            if (GUILayout.Button(label))
                Farm("night_event", "Đã cho sự kiện đêm: " + label.ToLowerInvariant() + ". Đang phát lại cảnh...", name: kind,
                    after: () => FarmNightEvents.Preview(this));
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Mở capsule")) Farm("capsule_open", "Capsule đã vỡ (Empty Capsule).");
        if (GUILayout.Button("Lục lại thùng rác")) Farm("trash_reset", "Các thùng rác hôm nay lục lại được.");
        if (GUILayout.Button("Đã lục >20 thùng")) Farm("trash_veteran", "Đã tính >20 lần lục (có thể ra Mũ Rác).");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Cho Prismatic Shard")) GiveItems("Đã thêm Prismatic Shard (đứng giữa 3 cột ở Sa mạc 37,11).", "object_74");
        if (GUILayout.Button("Cho Sweet Gem Berry")) GiveItems("Đã thêm Sweet Gem Berry (tượng ở Rừng Bí Mật).", "object_417");
        if (GUILayout.Button("Quên kiếm/Cannoli")) Farm("secrets_reset", "Galaxy Sword và Cannoli nhận lại được.");
        GUILayout.EndHorizontal();

        var horse = online.Snapshot?.horse;
        Section("Chuồng ngựa" + (horse == null || !horse.exists ? " (chưa có)" :
            $" (ngựa: {(string.IsNullOrEmpty(horse.name) ? "chưa đặt tên" : horse.name)}, ở {horse.location})"));
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Xây chuồng ngựa ngay phía trên chỗ đứng") && FarmerTile(out Vector2Int stableTile))
            Farm("stable", "Đã xây chuồng ngựa; ngựa đứng ở ô giữa hàng dưới.", x: stableTile.x, y: stableTile.y);
        if (GUILayout.Button("Cho Sáo gọi ngựa")) GiveItems("Đã thêm Sáo gọi ngựa.", HorseWorld.HorseFluteId);
        if (GUILayout.Button("Cho 2 mũ")) GiveItems("Đã thêm 2 mũ (đội cho ngựa).", "hat_0", "hat_5");
        GUILayout.EndHorizontal();
        GUILayout.Label("Thử: bấm ngựa để đặt tên/cưỡi; cầm mũ bấm ngựa; thổi sáo ở bản đồ ngoài trời.");

        DrawFishPondTools();
        DrawCoopEquipmentTools();
        DrawWizardTools();
    }

    /// <summary>Fish Pond (FishPonds.cs): an instant pond, days of growth, requests answered.</summary>
    private void DrawFishPondTools()
    {
        var ponds = online.Snapshot?.fishPonds;
        Section("Ao cá" + (ponds == null || ponds.Length == 0 ? " (chưa có)" : " (" + string.Join(", ", Array.ConvertAll(ponds,
            pond => string.IsNullOrEmpty(pond.fish) ? "trống" : $"{pond.fish} {pond.population}/{pond.maxOccupants}")) + ")"));
        GUILayout.Label("Xây ao 5x5 ngay phía trên chỗ đứng, thả sẵn 3 con:");
        GUILayout.BeginHorizontal();
        foreach (var (label, fish) in new[] { ("Trống", ""), ("Cá chép", "fish_142"), ("Cá tầm", "fish_698"), ("Mực", "fish_151"),
                     ("Lươn dung nham", "fish_162"), ("Cá nhầy", "fish_796"), ("San hô", "object_393"), ("Cua", "fish_717") })
            if (GUILayout.Button(label) && FarmerTile(out Vector2Int pondTile))
                Farm("fishpond", "Đã xây ao cá " + label.ToLowerInvariant() + ".", name: fish, points: 3, x: pondTile.x, y: pondTile.y);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("+1 ngày")) Farm("fishpond_days", "Mọi ao đã qua 1 buổi sáng.", points: 1);
        if (GUILayout.Button("+5 ngày")) Farm("fishpond_days", "Mọi ao đã qua 5 buổi sáng.", points: 5);
        if (GUILayout.Button("Hoàn thành yêu cầu")) Farm("fishpond_request", "Đã đáp ứng yêu cầu của mọi ao (sức chứa tăng).");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Cho vật liệu Robin"))
            Run("item", new StartupApiClient.AdminBody { itemId = "fish_152", amount = 5 }, "Đã thêm rong biển.",
                () => Run("item", new StartupApiClient.AdminBody { itemId = "fish_153", amount = 5 }, "Đã thêm tảo.",
                    () => Run("item", new StartupApiClient.AdminBody { itemId = "stone", amount = 200 }, "Đã thêm 5 rong biển, 5 tảo xanh, 200 đá.")));
        if (GUILayout.Button("Cho cá chép/cá tầm"))
            GiveItems("Đã thêm cá chép và cá tầm.", "fish_142", "fish_698");
        if (GUILayout.Button("Cho bảng hiệu")) GiveItems("Đã thêm 3 loại bảng hiệu.", "big_craftable_37", "big_craftable_38", "big_craftable_39");
        if (GUILayout.Button("Cho cần câu")) GiveItems("Đã thêm cần câu.", "fishing_rod");
        GUILayout.EndHorizontal();
        GUILayout.Label("Thử: cầm cá bấm ao để thả; bấm ao để lấy sản vật/mở bảng ao; câu trong ao bớt 1 cá; rìu gỡ bảng hiệu.");
    }

    private static void Section(string title)
    {
        GUILayout.Space(8f);
        GUILayout.Label("<b>" + title + "</b>", new GUIStyle(GUI.skin.label) { richText = true });
    }

    private void Farm(string id, string done, string name = null, int points = 0, int x = 0, int y = 0,
        System.Action after = null) =>
        Run("farm", new StartupApiClient.AdminBody { id = id, name = name, points = points, x = x, y = y }, done, after);

    /// <summary>The map tile the farmer stands on (map rows, y down).</summary>
    private static bool FarmerTile(out Vector2Int tile)
    {
        tile = default;
        var motor = LocationManager.Instance?.LocalFarmer?.GetComponent<CharacterMotor>();
        if (motor == null) return false;
        tile = NpcPathfinder.WorldToTile(motor.StandingPosition);
        return true;
    }

    /// <summary>Adds one of each item, one request after another (the panel runs one at a time).</summary>
    private void GiveItems(string done, params string[] itemIds) => GiveNext(itemIds, 0, done);

    private void GiveNext(string[] itemIds, int index, string done)
    {
        if (index >= itemIds.Length) { message = done; return; }
        Run("item", new StartupApiClient.AdminBody { itemId = itemIds[index], amount = itemIds[index].StartsWith("seeds_", StringComparison.Ordinal) ? 9 : 1 },
            done, () => GiveNext(itemIds, index + 1, done));
    }
}
