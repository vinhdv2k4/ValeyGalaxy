using System;
using UnityEngine;

/// <summary>
/// ShopMenu.setUpShopOwner: each shop's portrait and the line under it. JojaMart, the clinic, the ice cream stand and
/// the festival booths open without an owner and show neither. The original's string file is not in the project, so
/// the lines are written here in Vietnamese after the originals.
/// </summary>
public sealed partial class NpcShop
{
    private static bool HasOwner(string shop) => shop is "Pierre" or "Robin" or "Clint" or "Marnie" or "Marlon" or
        MarlonRecoveryShop or "Willy" or "Gus" or "Sandy" or "Krobus" or "Dwarf" or TravelerShopName or HatMouseShopName or
        DesertTraderShopName or FestivalPrefix + "night_market" or FestivalPrefix + "night_market.magic" or
        FestivalPrefix + "night_market.traveler";

    private static Sprite OwnerPortrait(string shop)
    {
        Sprite portrait;
        if (shop is "Krobus" or "Dwarf")
        {
            var files = Resources.Load<NpcDialogueFiles>("NpcDialogueFiles");
            portrait = files == null ? null : shop == "Krobus" ? files.krobusPortrait : files.dwarfPortrait;
        }
        else
        {
            var catalog = Resources.Load<NpcCatalog>("NpcCatalog");
            if (catalog == null) return null;
            portrait = shop is "Marlon" or MarlonRecoveryShop ? catalog.marlon?.portrait
                : catalog.characters?.Find(npc => npc != null && npc.name == shop)?.portrait;
        }
        return portrait == null ? null : NpcSprites.PortraitFrame(portrait, 0);
    }

    /// <summary>
    /// The owner's line. Two dice as in the original: <c>day</c> is seeded by the world and the day, so the line stays
    /// all day; Game1.random is rolled at each opening.
    /// </summary>
    private static string OwnerLine(string shop, StockItem[] stock)
    {
        var clock = FarmDayClock.Instance;
        int dayOfMonth = clock != null ? clock.Date.DayOfSeason : 1;
        // GameStateEndpoints.WorldGameId.
        var day = new System.Random(unchecked(265319482 + (clock != null ? clock.Day : 1)));
        static int Roll(int sides) => UnityEngine.Random.Range(0, sides);
        string NameOf(int index) => index < 0 || index >= stock.Length ? null
            : ShopDisplayName(stock[index].ItemId, FindItem(stock[index].ItemId));
        switch (shop)
        {
            case "Clint":
                return Roll(3) switch
                {
                    0 => "Lười tự đi đào quặng à? Không sao.",
                    1 => "Tôi có ít cục kim loại thô để bán đây. Cứ xem đi.",
                    _ => "Anh muốn bán kim loại, quặng hay khoáng sản à?"
                };
            case "Robin":
            {
                int roll = Roll(5);
                string item = roll == 4 && stock.Length > 2 ? NameOf(UnityEngine.Random.Range(2, stock.Length)) : null;
                string[] praise = { "tuyệt đẹp", "ấm cúng", "rất sang", "thật đáng yêu" };
                return roll switch
                {
                    0 => "Cần vật liệu xây dựng à? Hay là muốn trang trí lại nhà cửa?",
                    1 => "Tôi có đồ nội thất tự tay làm, mỗi ngày một khác.",
                    2 => "Tôi có mấy món nội thất tuyệt lắm đây.",
                    _ when item != null => $"Tôi có món {item} này, đặt trong nhà cậu sẽ {praise[Roll(praise.Length)]} cho xem.",
                    _ => "Có vật liệu xây dựng nào thừa để bán không?"
                };
            }
            case "Willy":
                return Roll(20) == 0 ? "Xin lỗi vì cái mùi nhé." : "Cần đồ câu cá à? Cháu đến đúng chỗ rồi đấy.";
            case "Pierre":
                if (dayOfMonth == 28) return "Mùa này sắp hết rồi. Ngày mai tôi sẽ thay hàng mới.";
                return "Chào mừng đến cửa hàng Pierre! " + (dayOfMonth % 7) switch
                {
                    1 => "Cần mua gì không?",
                    2 => "Đừng quên ghé xem hàng mới của hôm nay nhé!",
                    3 => "Tôi giúp gì được cho cậu?",
                    4 => "Tôi chỉ bán hàng tốt nhất thôi.",
                    5 => "Tôi có hàng chất lượng đây.",
                    6 => "Đang tìm mua gì à?",
                    _ => "Cần ít đồ dùng không?"
                };
            case "Dwarf":
                return "Mua gì không?";
            case HatMouseShopName:
                return "Hê lô, bạn. Có mang xu hông? Tốt. Tui bán mũ.";
            case "Krobus":
                return "Những món quý hiếm... Cậu xem thử đi...";
            case TravelerShopName:
                switch (day.Next(5))
                {
                    case 0: return "Tôi có mỗi thứ một ít. Cứ xem đi!";
                    case 1: return "Tôi lén đưa số hàng này ra khỏi Đế quốc Gotoro. Chứ cậu nghĩ vì sao chúng đắt thế?";
                    case 2: return "Tuần nào tôi cũng có hàng mới, nhớ quay lại nhé!";
                    case 3 when stock.Length > 0:
                        return $"Để xem... À! Tôi có đúng thứ cậu cần đây: {NameOf(day.Next(stock.Length))}!";
                    default: return "Vùng quê của cậu đẹp thật. Đây là một trong những chỗ dừng chân tôi thích nhất. Con heo cũng thích.";
                }
            case "Marnie":
                return day.NextDouble() < 0.0001 ? "*thở dài*... Lúc cửa mở, tôi cứ tưởng là Lewis." : "Đồ dùng cho vật nuôi đây!";
            case "Gus":
                switch (Roll(4))
                {
                    case 0: return "Dùng gì nào?";
                    case 1 when stock.Length > 0:
                        return $"Ngửi thấy mùi gì không? Là món {NameOf(day.Next(stock.Length))} đấy.";
                    case 2: return "Đói à? Khát à? Tôi có đúng thứ cậu cần.";
                    default: return "Chào mừng đến quán Stardrop! Tôi lấy gì cho cậu đây?";
                }
            case "Marlon":
            {
                string line = day.Next(4) switch
                {
                    0 => "Hang động nguy hiểm lắm. Nhớ chuẩn bị cho kỹ.",
                    1 => "Đang tìm một thanh kiếm mới à?",
                    2 => "Chào mừng đến Hội Mạo Hiểm.",
                    _ => "Có diệt được con quái vật nào không? Ta sẽ mua chiến lợi phẩm."
                };
                return day.NextDouble() < 0.001 ? "Chà, lâu lắm rồi mới có một nhà thám hiểm thực thụ bước qua cánh cửa đó." : line;
            }
            case MarlonRecoveryShop:
                return "Ta tìm lại được vài món cháu đánh mất. Cháu chỉ chuộc được một món thôi, chọn cho kỹ nhé.";
            case "Sandy":
                return day.NextDouble() < 0.0001 ? "Tôi có đúng thứ cậu cần đấy." : "Những món này cậu không tìm được ở nơi nào khác đâu!";
            case DesertTraderShopName:
            {
                string line = day.Next(2) == 0 ? "Ta không nhận vàng. Ta chỉ đổi hàng lấy hàng thôi." : "Hàng của ta đều là loại thượng hạng. Cậu có gì để đổi?";
                if (day.NextDouble() >= 0.2) return line;
                return day.Next(2) == 0 ? "Sa mạc rộng lớn lắm, nhưng ta thuộc từng đụn cát." : "Chào mừng, hỡi người bạn phương xa. Lại gần đây mà xem.";
            }
            case FestivalPrefix + "night_market":
                return "Hàng lạ từ khắp các đại dương đây. Cứ thong thả mà xem.";
            case FestivalPrefix + "night_market.magic":
                return "Thuyền phép xin chào... Mỗi đêm một món khác.";
            case FestivalPrefix + "night_market.traveler":
                return "Không ngờ gặp tôi ở đây phải không? Chợ Đêm thì tôi không bỏ lỡ được.";
            default:
                return null;
        }
    }
}
