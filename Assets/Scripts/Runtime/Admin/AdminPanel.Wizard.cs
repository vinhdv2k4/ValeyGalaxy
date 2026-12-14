using UnityEngine;

/// <summary>
/// "Nông trại" tab: the Wizard's buildings and the totems (WizardBuildings.cs) — the Magic Ink on
/// or off, an instant obelisk, Junimo Hut or Gold Clock above the farmer, the book's materials and
/// a stack of every totem.
/// </summary>
internal sealed partial class AdminPanel
{
    private void DrawWizardTools()
    {
        bool ink = online.Snapshot?.milestones?.HasSeen(WizardMagic.MagicInkFlag) == true;
        Section("Pháp sư: công trình và vật tổ" + (ink ? " (đã có Mực ma thuật)" : " (chưa có Mực ma thuật)"));
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Có Mực ma thuật")) Farm("wizard_ink", "Đã có Mực ma thuật: đọc được sách ở nhà Pháp sư.");
        if (GUILayout.Button("Bỏ Mực ma thuật")) Farm("wizard_ink_reset", "Đã bỏ Mực ma thuật: lọ mực lại ở Túp lều phù thủy.");
        if (GUILayout.Button("Cho vật liệu + tiền")) Farm("wizard_materials", "Đã thêm đủ vật liệu và tiền cho cả 5 công trình.");
        if (GUILayout.Button("Cho 5 mỗi vật tổ")) Farm("wizard_totems", "Đã thêm 5 vật tổ mỗi loại (trang trại, núi, biển, sa mạc, mưa).");
        GUILayout.EndHorizontal();
        GUILayout.Label("Xây ngay (3x2) phía trên chỗ đứng:");
        GUILayout.BeginHorizontal();
        foreach (var (label, kind) in new[] { ("Lều Junimo", WizardMagic.JunimoHutKind), ("Tháp Đất", WizardMagic.EarthObeliskKind),
                     ("Tháp Nước", WizardMagic.WaterObeliskKind), ("Tháp Sa mạc", WizardMagic.DesertObeliskKind),
                     ("Đồng hồ Vàng", WizardMagic.GoldClockKind) })
            if (GUILayout.Button(label) && FarmerTile(out Vector2Int tile))
                Farm("wizard_build", $"Đã xây {label}.", name: kind, x: tile.x, y: tile.y);
        GUILayout.EndHorizontal();
        GUILayout.Label("Thử: bấm sách ở nhà Pháp sư (2,13); bấm tháp để dịch chuyển; cầm vật tổ rồi bấm chuột phải.");
    }
}
