using System.Linq;
using UnityEngine;

/// <summary>
/// The fair's fortune teller (Event.readFortune): who the farmer's closest friend is, who their
/// romance is heading towards, what their best skill shows, then the closing lines. Text from
/// Strings/StringsFromCSFiles Event.cs.1810-1853.
/// </summary>
internal static class FairFortune
{
    // Marriage candidates (Data/Characters "CanBeRomanced"); the first six are women.
    private static readonly string[] Romanceable =
        { "Abigail", "Penny", "Leah", "Maru", "Haley", "Emily", "Sebastian", "Sam", "Elliott", "Harvey", "Alex", "Shane" };
    private static readonly string[] NotVillagers = { "Marlon", "Gil", "Dwarf", "Krobus", "Wizard", "Sandy", "Leo" };

    internal const string Question = "À, phải rồi... quả cầu pha lê của ta đang cuộn xoáy những hình ảnh về tương lai của con đấy.";

    internal static string Compose(OnlineGameState online)
    {
        var catalog = Resources.Load<NpcCatalog>("NpcCatalog");
        var villagers = catalog?.characters.Select(npc => npc.name)
            .Where(name => !NotVillagers.Contains(name)).Distinct().ToArray() ?? new string[0];
        int Points(string name) => online?.GetNpcFriendshipPoints(name) ?? 0;
        string friend = villagers.Where(name => !Romanceable.Contains(name)).OrderByDescending(Points).FirstOrDefault();
        string romance = Romanceable.OrderByDescending(Points).FirstOrDefault();
        var pages = new string[5];

        // Utility.getTopNonRomanticInterest, more than 100 points.
        if (friend != null && Points(friend) > 100)
        {
            int close = villagers.Count(name => Points(name) >= Points(friend) - 100 && Points(name) <= Points(friend));
            pages[0] = close > 3 && Random.value < 0.5f
                ? "À... Ta thấy con ở quán rượu, xung quanh toàn bạn bè. Có vẻ con chẳng thiên vị ai... con được mọi người quý mến!"
                : Random.Range(0, 4) switch
                {
                    0 => $"À... phải rồi. Ta thấy con ở bãi biển. Có sự kiện gì đó đang diễn ra. Con tiến lại gần {friend} và nói điều gì đó thật vui... Hừm... Có vẻ hai người là bạn tốt.",
                    1 => $"À... phải rồi. Hôm nay là sinh nhật của {friend}. Họ tưởng mọi người đã quên, nhưng rồi con xuất hiện với một món quà xinh xắn. Đúng là một người bạn tốt.",
                    2 => $"Hừm... Ta thấy con nằm trên một chiếc giường bệnh... Trông như bệnh viện. {friend} ở bên trò chuyện trong lúc con hồi phục. Thật là một người bạn tốt.",
                    _ => $"À... Đúng vậy. Ta thấy con trong một căn phòng, đang trò chuyện với một người... Ồ! Đó là {friend}. Có vẻ hai người rất thân."
                };
        }
        else pages[0] = "Hừm... Ta thấy con ngồi trên chiếc ghế êm ái cạnh lò sưởi... xung quanh toàn là xa hoa, vậy mà lòng con đầy cô đơn tuyệt vọng.";

        // Utility.getTopRomanticInterest, more than 250 points.
        if (romance != null && Points(romance) > 250)
        {
            int rivals = Romanceable.Count(name => Points(name) >= Points(romance) - 100 && Points(name) <= Points(romance));
            bool woman = System.Array.IndexOf(Romanceable, romance) < 6;
            pages[1] = rivals > 2
                ? "...Ồ? Có vẻ con sẽ khiến không ít trái tim tan vỡ... Con đang đùa giỡn với những người đặt niềm tin vào con sao? Hừm..."
                : Random.Range(0, 4) switch
                {
                    0 or 1 => $"Giờ ta thấy con và {romance} trên một cánh đồng cỏ. Trông hai người thật hạnh phúc.",
                    2 => (woman ? "Ồ... Trời tối rồi, và ta thấy con cùng một cô gái. Cô ấy trông đầy hy vọng, háo hức được ở bên con."
                                : "Ồ... Trời tối rồi, và ta thấy con cùng một chàng trai. Anh ấy trông đầy hy vọng, háo hức được ở bên con.") +
                         $" Hừm... tên của người này là gì nhỉ? ... Ta nghĩ nó bắt đầu bằng chữ '{romance[0]}'.",
                    _ => $"Thú vị đấy... Ta thấy con và {romance} cùng làm việc trên một nông trại. Trông con rất hài lòng về điều gì đó."
                };
        }
        else pages[1] = "Giờ ta thấy con ở tuổi trung niên, đi dạo qua thị trấn lúc chạng vạng. Con dừng lại bên một ô cửa sổ, nhìn một gia đình đang ăn tối. Con cúi đầu rồi vội bước vào bóng tối.";

        // Utility.getHighestSkill.
        int[] levels = online?.Snapshot?.skillLevels ?? new int[5];
        int best = 0;
        for (int skill = 1; skill < levels.Length && skill < 5; skill++) if (levels[skill] > levels[best]) best = skill;
        pages[2] = best switch
        {
            1 => "Quả cầu pha lê đã chuyển cảnh... Giờ ta thấy con thư thả bên bờ sông, tay cầm cần câu. Ồ! Hình như có con gì to lắm đã cắn câu!",
            2 => "Quả cầu pha lê đã chuyển cảnh... Là con... trong khu rừng. Con phát hiện vài cây nấm quý hiếm ngon lành nấp dưới bụi cỏ... thật là một phát hiện!",
            3 => "Quả cầu pha lê đã chuyển cảnh... Ta thấy con ở một nơi tối tăm... nhưng con đang ngắm nghía một viên đá quý tuyệt đẹp! Nó lấp lánh dưới ánh đèn lồng nhỏ.",
            4 => "Quả cầu pha lê đã chuyển cảnh... A! Con đang chiến đấu! Có thứ gì đó đáng sợ lao tới từ bóng tối, nhưng trông con đã sẵn sàng đối mặt.",
            _ => "Quả cầu pha lê đã chuyển cảnh... Giờ ta thấy con đang thu hoạch một quả dưa căng mọng. Con đang ở trên một nông trại tuyệt đẹp, tràn đầy sức sống!"
        };
        pages[3] = "À... quả cầu pha lê đã mờ đi rồi. Ta chỉ giúp được con đến thế thôi.";
        pages[4] = "Giờ hãy nhớ rằng tương lai không khắc trên đá! Những gì ta nói hôm nay vẫn có thể thay đổi, nếu con quyết tâm. Tạm biệt.";
        return string.Join("^^", pages);
    }
}

/// <summary>The fair's free food table: a Survival Burger, eaten on the spot (eatObject(241), overriding fullness).</summary>
internal static class FairFreeFood
{
    internal static void Eat(NetworkCharacterStats stats)
    {
        var burger = ScriptableObject.CreateInstance<ItemData>();
        burger.itemId = "object_241";
        burger.displayName = "Survival Burger";
        burger.edibility = 50;
        burger.foodBuff = new FoodBuffModifiers { foraging = 3 };
        burger.buffDurationMinutes = 335;
        stats?.ApplyFood(burger);
        GameAudio.Play("eat");
        NpcConversation.ShowNotice("Bạn đã ăn một chiếc Survival Burger miễn phí. Năng lượng được hồi phục!");
    }
}
