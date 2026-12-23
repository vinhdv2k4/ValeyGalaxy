using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>The page after the night: what the day that ended brought in and cost, by reason (DaySummary on the server).</summary>
internal static class NightLedger
{
    private const int MostRows = 8;
    private const float RowHeight = 40f, Width = 1040f, Height = 600f;
    private static readonly Color Income = new(0f, 0.42f, 0.08f), Expense = new(0.62f, 0.08f, 0.05f);

    // The server's MoneyReason names.
    private static readonly Dictionary<string, string> Names = new()
    {
        ["shipping"] = "Bán qua thùng hàng", ["shop_sale"] = "Bán ở cửa hàng", ["shop_purchase"] = "Mua ở cửa hàng",
        ["buy_back"] = "Mua lại đồ đã bán", ["animal_sale"] = "Bán vật nuôi", ["animal_purchase"] = "Mua vật nuôi",
        ["building"] = "Xây công trình", ["house"] = "Nâng cấp nhà", ["rent"] = "Tiền thuê đất",
        ["land_rent"] = "Thuê thêm đất", ["land_unlock"] = "Mở khóa đất", ["auction_bid"] = "Đặt giá đấu giá", ["auction_refund"] = "Hoàn tiền đấu giá",
        ["pass_out"] = "Ngất ngoài đường", ["knockout"] = "Bị thương", ["quest"] = "Thưởng nhiệm vụ",
        ["letter"] = "Tiền trong thư", ["event_reward"] = "Thưởng sự kiện", ["event_purchase"] = "Mua ở sự kiện", ["season_reward"] = "Thưởng mốc cuối mùa",
        ["service"] = "Dịch vụ", ["tool_upgrade"] = "Nâng cấp dụng cụ", ["travel"] = "Đi lại",
        ["community"] = "Đóng góp cộng đồng", ["trash_refund"] = "Tiền từ đồ bỏ đi", ["story"] = "Cốt truyện",
        ["admin"] = "Công cụ thử nghiệm"
    };

    /// <summary>Whether there is anything to show for the day.</summary>
    internal static bool Has(OnlineDaySummary summary, int day) =>
        summary != null && summary.day == day && summary.lines is { Length: > 0 };

    internal static void Draw(OnlineDaySummary summary, string date, float canvasWidth, float canvasHeight)
    {
        float left = Mathf.Floor((canvasWidth - Width) / 2f), top = Mathf.Floor((canvasHeight - Height) / 2f);
        StardewUiAtlas.DrawTextureBox(new Rect(left, top, Width, Height), StardewUiAtlas.Cursors,
            new Rect(384, 373, 18, 18), Color.white, 4f, false);
        GameText.Draw(new Rect(left, top + 28f, Width, 56f), "Thu chi " + date, GameText.Face.Dialogue, centered: true);
        const float half = Width / 2f;
        Column("Thu", summary.lines.Where(line => line.amount > 0), summary.income, Income, left + 40f, top + 100f, half - 64f);
        Column("Chi", summary.lines.Where(line => line.amount < 0), -summary.expense, Expense, left + half + 24f, top + 100f, half - 64f);

        long net = summary.income - summary.expense;
        float bottom = top + Height - 92f;
        GameText.DrawAt(new Vector2(left + 40f, bottom), (net >= 0 ? "Lãi: " : "Lỗ: ") + $"{Math.Abs(net):N0}g",
            GameText.Face.Dialogue, net >= 0 ? Income : Expense, GameText.Shadow.None);
        Right($"Còn lại: {summary.money:N0}g", left + Width - 40f, bottom, GameText.Face.Dialogue, null);
    }

    private static void Column(string title, IEnumerable<OnlineDaySummaryLine> lines, long total, Color color,
        float x, float y, float width)
    {
        GameText.DrawAt(new Vector2(x, y), title, GameText.Face.Dialogue, color, GameText.Shadow.None);
        Right(Signed(total), x + width, y, GameText.Face.Dialogue, color);
        y += 60f;
        // The server sends the largest first; what does not fit is added up in the last row.
        var all = lines.ToList();
        int shown = all.Count > MostRows ? MostRows - 1 : all.Count;
        for (int i = 0; i < shown; i++, y += RowHeight)
            Row(Names.TryGetValue(all[i].reason ?? "", out string name) ? name : "Khác", all[i].amount, x, y, width);
        if (shown < all.Count) Row("Các khoản khác", all.Skip(shown).Sum(line => line.amount), x, y, width);
        if (all.Count == 0) GameText.DrawAt(new Vector2(x, y), "Không có", GameText.Face.Small, null, GameText.Shadow.None);
    }

    private static void Row(string name, long amount, float x, float y, float width)
    {
        GameText.DrawAt(new Vector2(x, y), name, GameText.Face.Small, null, GameText.Shadow.None);
        Right(Signed(amount), x + width, y, GameText.Face.Small, null);
    }

    private static string Signed(long amount) => (amount > 0 ? "+" : amount < 0 ? "-" : "") + $"{Math.Abs(amount):N0}g";

    private static void Right(string text, float right, float y, GameText.Face face, Color? color) =>
        GameText.DrawAt(new Vector2(right - GameText.Measure(text, face), y), text, face, color, GameText.Shadow.None);
}
