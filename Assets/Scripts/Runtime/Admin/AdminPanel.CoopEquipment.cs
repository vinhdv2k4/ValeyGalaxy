using System;
using UnityEngine;

/// <summary>
/// "Nông trại" tab: coop and barn equipment (CoopBarnEquipment.cs) — instant buildings and
/// upgrades, eggs and equipment, incubators ready now, a winter night for the Heater and a morning
/// for the Auto-Grabber and Auto-Petter.
/// </summary>
internal sealed partial class AdminPanel
{
    private void DrawCoopEquipmentTools()
    {
        var snapshot = online.Snapshot;
        Section($"Chuồng gà / chuồng bò (cỏ khô trong silo: {snapshot?.piecesOfHay ?? 0}/{snapshot?.hayCapacity ?? 0})");
        GUILayout.Label("Xây ngay, cửa ngay phía trên chỗ đứng:");
        GUILayout.BeginHorizontal();
        foreach (var (label, kind, level) in new[] { ("Coop", "Coop", 1), ("Big Coop", "Coop", 2), ("Deluxe Coop", "Coop", 3),
                     ("Barn", "Barn", 1), ("Big Barn", "Barn", 2), ("Deluxe Barn", "Barn", 3) })
            if (GUILayout.Button(label) && FarmerTile(out Vector2Int tile))
                Farm("coop_build", $"Đã xây {label}.", name: kind, points: level, x: tile.x, y: tile.y);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Nâng mọi chuồng +1 cấp ngay"))
            Farm("coop_upgrade", "Đã nâng cấp; đồ đặt bên trong được dời theo, Big Coop có máy ấp.");
        if (GUILayout.Button("Vật nuôi ra sản phẩm ngay"))
            Farm("coop_produce", "Mọi vật nuôi đã lớn và có sản phẩm (trứng trên sàn, sữa/len chờ thu).");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Cho trứng các loại"))
            GiveItems("Đã thêm trứng trắng, nâu, vịt, hư không, vàng, khủng long, đà điểu.", "object_176", "object_180",
                "object_442", "object_305", "object_928", "object_107", "object_289");
        if (GUILayout.Button("Cho thiết bị"))
            GiveItems("Đã thêm Máy sưởi, Máy tự gom, Máy vuốt ve tự động, Máy ấp trứng đà điểu.", "big_craftable_104",
                "big_craftable_165", "big_craftable_272", "big_craftable_254");
        if (GUILayout.Button("Cho máy chế biến"))
            GiveItems("Đã thêm máy làm mayonnaise, ép phô mai, dệt vải, ép dầu.", "big_craftable_24", "big_craftable_16",
                "big_craftable_17", "big_craftable_19");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Máy ấp xong ngay")) Farm("coop_hatch_now", "Trứng đã sẵn sàng nở: vào lại chuồng để đặt tên.");
        if (GUILayout.Button("Sáng nay: tự gom + vuốt ve"))
            Farm("coop_morning", "Máy tự gom đã gom sản phẩm, máy vuốt ve đã vuốt ve vật nuôi.");
        if (GUILayout.Button("Đêm mùa đông (thử máy sưởi)"))
            Farm("coop_winter_night", "Đêm lạnh: chuồng có máy sưởi vui 255, chuồng không có tụt về 150.");
        GUILayout.EndHorizontal();
        GUILayout.Label("Thử: cầm trứng bấm máy ấp trong Big Coop; cầm cỏ khô bấm máng ăn tự động để đổ vào silo.");
    }
}
