using System;
using System.Linq;

/// <summary>
/// Data/mail "RobinCooking", "KrobusCrafting"...: a villager who is close enough mails a recipe. Reading the letter
/// teaches it (LetterViewerMenu), and the letter ends with what was learned.
/// </summary>
internal static class RecipeLetters
{
    private const string KrobusLetter = "KrobusCrafting";

    internal static string[] Waiting(OnlineGameSnapshot snapshot) => snapshot?.cooking?.letters ?? Array.Empty<string>();

    private static string Sender(string npc) => npc == KrobusLetter ? "Krobus" : npc;

    internal static string Title(string npc) => "Thư của " + NpcNames.Of(Sender(npc));

    internal static void Open(OnlineGameState online, string npc, Action refreshMailbox)
    {
        if (online == null || online.Snapshot == null) return;
        string[] knownDishes = online.Snapshot.cooking?.known ?? Array.Empty<string>();
        online.ReadRecipeLetter(npc, error =>
        {
            refreshMailbox?.Invoke();
            if (error != null) { NpcConversation.ShowNotice(error); return; }
            string learned = npc == KrobusLetter
                ? "chế tạo: " + (online.ResolveItem("big_craftable_39")?.displayName ?? "Dark Sign")
                : (online.Snapshot.cooking?.known ?? Array.Empty<string>()).Except(knownDishes).FirstOrDefault() is string dish
                    ? "nấu ăn: " + FarmhouseKitchen.RecipeDisplayName(online, dish) : null;
            NpcConversation.ShowLetter(Body(npc, StartupSession.Farmer?.name ?? "bạn") + $"^   -{NpcNames.Of(Sender(npc))}" +
                (learned == null ? "" : $"^^(Đã học công thức {learned})"), false, null);
        });
    }

    private static string Body(string npc, string farmer) => npc switch
    {
        "Robin" => $"{farmer} thân mến,^đây là một công thức cũ mà bà của tôi truyền lại. Chúc ngon miệng!^",
        "Demetrius" => "Tôi muốn nói lời cảm ơn vì bạn đã quan tâm đến công việc của tôi. Đây là một công thức nấu ăn mà tôi thích.^",
        "Linus" => $"{farmer},^dạo này bạn thế nào? Tôi gửi kèm cách làm một trong những món cá tôi thích nhất.^",
        "Pierre" => "TUYỆT MẬT:^Đây là công thức bánh tart việt quất trứ danh của tôi.^Đừng kể với ai nhé! Tôi đưa cho bạn vì chúng ta là bạn thân.^",
        "Caroline" => $"{farmer} thân mến,^Không gì thỏa mãn hơn việc nấu ăn bằng rau tươi hái từ chính khu vườn của mình! Tôi gửi kèm một công thức để giúp bạn. Giữ gìn sức khỏe nhé,^",
        "George" => "Ta nghĩ nên đưa cho cậu cái công thức ta để quên đâu đó. Cố đừng làm cháy đấy.^",
        "Evelyn" => $"{farmer} thân mến,^Bình thường bà không cho ai công thức của mình đâu... nhưng cháu đã quá tốt với George và bà, nên bà chép lại món này cho cháu.^",
        "Pam" => "Này nhóc,^đây là công thức món ngon mà ông già ta hay làm. Nấu từ từ thôi nhé.^",
        "Lewis" => $"{farmer},^nhớ ăn uống lành mạnh, không thì cháu sẽ chẳng còn sức mà làm việc! Ta gửi kèm một trong những công thức ta thích nhất. Nhớ dùng cà chua chín nhé!^",
        "Gus" => $"{farmer} thân mến,^Đây là một công thức từ quán rượu của tôi. Tôi chỉ chia sẻ với bạn tốt thôi!^",
        "Clint" => "À, tôi có biết vài công thức.^Tôi nghĩ nên gửi cho bạn một cái... biết đâu nó giúp bạn đào được nhiều quặng hơn hay gì đó.^Giữ sức khỏe nhé.^",
        "Jodi" => $"{farmer},^công thức này của tôi từng đoạt giải nhất một cuộc thi nấu ăn! Mong là bạn thích. Cảm ơn vì đã là bạn của tôi!^",
        "Kent" => "Tôi học được công thức này ở nước ngoài. Chúc ngon miệng.^Cảm ơn vì đã làm tôi cảm thấy được chào đón.^^",
        "Emily" => $"{farmer}!^Lật lá thư này lại để xem cách làm một bữa ăn siêu tốt cho sức khỏe!^Bạn sẽ thấy tràn đầy năng lượng. Hẹn sớm gặp lại.^",
        "Marnie" => "Hàng xóm thân mến,^Khi không chăm sóc động vật, tôi thích thử nghiệm trong bếp. Vì chúng ta đã thành bạn bè, tôi muốn chia sẻ vài công thức với bạn.^Mong là bạn thích món này!^",
        "Shane" => $"{farmer},^tôi tìm thấy công thức này trong một cuốn tạp chí và thấy nó khá thú vị. Nếu bạn làm thì cứ cho tôi nếm thử nhé. hehe.^",
        "Sandy" => $"{farmer} thân mến,^Ở ngoài sa mạc này tôi chán quá nên đã viết thư cho bạn. Tôi gửi kèm công thức một món súp tuyệt ngon. Sớm đến thăm tôi nhé!^",
        "Willy" => $"{farmer} thân mến,^Tôi muốn chia sẻ một công thức nấu ăn cũ mà ông già tôi hay làm. Quan trọng là cá phải TƯƠI.^",
        "Leo" => $"{farmer},^Đây là một món ăn ở nhà cháu, cháu và gia đình cháu rất thích. Mong là bạn thích nó.^^Tái bút: chú Willy giúp cháu viết thư này.^",
        KrobusLetter => $"{farmer}, tôi không rõ hệ thống thư từ của loài người hoạt động thế nào, nên tôi đã nhờ Pháp sư giúp viết lá thư này.^^Mong là bạn vẫn ổn.^^Tôi muốn chia sẻ điều này với bạn... đây là ghi chép về cách dân tộc tôi làm một món đồ.^^",
        _ => ""
    };
}
