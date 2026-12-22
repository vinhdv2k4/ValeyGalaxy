using System;

/// <summary>
/// Data/mail of the story quests and the special orders (guildQuest, skullCave, the Mayor's prizes, the orders' thanks): the
/// server says which wait; opening one takes what is in it (LetterViewerMenu).
/// </summary>
internal static class QuestLetters
{
    internal static string[] Waiting(OnlineGameSnapshot snapshot) => snapshot?.quests?.letters ?? Array.Empty<string>();

    internal static string Title(string letter) => Text(letter, "").Title;

    internal static void Open(OnlineGameState online, string letter, Action refreshMailbox)
    {
        if (online == null || online.Snapshot == null) return;
        var (_, body, learned) = Text(letter, StartupSession.Farmer?.name ?? "bạn");
        bool wizardPaper = letter.StartsWith("Wizard", StringComparison.Ordinal);
        if (letter is "guildQuest" or "skullCave")
        {
            NpcConversation.ShowLetter(body, wizardPaper, () => online.ReadQuestLetter(letter, (_, error) =>
            {
                refreshMailbox?.Invoke();
                if (string.IsNullOrEmpty(error)) GameAudio.Play("newArtifact");
                else NpcConversation.ShowNotice(error);
            }));
            return;
        }
        online.ReadQuestLetter(letter, (snapshot, error) =>
        {
            refreshMailbox?.Invoke();
            if (!string.IsNullOrEmpty(error)) { NpcConversation.ShowNotice(error); return; }
            string added = learned.Length > 0 ? $"^^(Đã học công thức chế tạo: {online.ResolveItem(learned)?.displayName ?? learned})" : "";
            if (snapshot?.letterGift is { amount: > 0 } gift && !string.IsNullOrEmpty(gift.itemId))
                added += $"^^(Kèm theo: {online.ResolveItem(gift.itemId)?.displayName ?? gift.itemId}{(gift.amount > 1 ? " ×" + gift.amount : "")})";
            NpcConversation.ShowLetter(body + added, wizardPaper, null);
        });
    }

    private static (string Title, string Body, string Learned) Text(string letter, string farmer) => letter switch
    {
        "guildQuest" => ("Nhiệm vụ diệt slime", "Ta thấy cháu đã khám phá hầm mỏ cũ. Cháu có tinh thần của một nhà phiêu lưu, điều đó thì ta nhìn ra được.^Nếu diệt được 10 con slime, cháu sẽ xứng đáng có chỗ trong Hội Phiêu lưu của ta.^Cẩn thận nhé.    -Marlon", ""),
        "skullCave" => ("Thử thách của Qi", "Ta thấy ngươi đã vào Hang Đầu Lâu. Giỏi lắm.^Ta có một thử thách hay hơn cho ngươi đây. Hãy xuống sâu ít nhất 25 tầng. Ta sẽ gửi cả một núi tiền nếu ngươi làm được.^  Bạn của ngươi, Ngài Qi", ""),
        "QiChallengeComplete" => ("Hoàn thành thử thách của Qi", "Ngươi làm được rồi.^Ta rất ấn tượng.^Hãy tận hưởng phần thưởng.^   -Qi^^(Kèm theo: 10.000g)", ""),
        "quest10" => ("Hàng xóm tốt nhất", $"{farmer},^Ta nghe nói cháu đã giúp đỡ nhiều người trong thị trấn! Ai cũng rất biết ơn. Ta trao cho cháu giải \"Hàng xóm tốt nhất\" của tháng này (kèm một khoản tiền thưởng nhỏ). Cứ tiếp tục như thế nhé!^   -Thị trưởng^^(Kèm theo: 500g)", ""),
        "quest35" => ("Lời cảm ơn của Lewis", $"{farmer} thân mến,^Từ khi chuyển đến đây cháu đã giúp thị trấn nhiều quá... mọi người cứ kể mãi với ta về những điều tuyệt vời cháu làm cho họ! Hãy nhận phần quà cảm ơn này.^   -Thị trưởng^^(Kèm theo: 2.500g)", ""),
        "willyBugWadCutscene" => ("Lời cảm ơn của Willy", "^^   -Willy", "object_877"),
        "pamNewChannel" => ("Mách nước của Pam", "Này nhóc,^^Cảm ơn vì thứ 'nước' đó. Hương vị của nó đúng là... có một không hai.^^À này, cháu đã bao giờ dò đến kênh 736 chưa? Đó là chương trình câu cá theo mùa, biết đâu cháu lại thích.^^Giữ sức khỏe,^-Pam", ""),
        "MSB_Pierre" => ("Nông sản thượng hạng của Pierre", $"{farmer} thân mến,^^Chắc là mọi người không mê 'Nông sản thượng hạng của Pierre' như tôi mong đợi...^^Dù sao thì, đây là 'Thùng gửi hàng mini' cũ của tôi.^Lần tới khi có nông sản xứng với thương hiệu cao cấp 'Thượng hạng Pierre', cậu gửi chúng cho tôi nhé?^^   -Pierre", ""),
        "MSB_Lewis" => ("Lời cảm ơn của Lewis", $"{farmer},^Ta muốn cảm ơn cháu vì đã lo đơn đặt hàng của ta. Công sức của cháu đã làm đẹp thêm hình ảnh Thị trấn Pelican.^Đây là một 'Thùng gửi hàng mini', chút lòng thành của ta.^Đặt nó ở đâu cũng được, ta sẽ ghé qua khi đi vòng.^^   -Lewis", ""),
        "emilyStones" => ("Đá quý của Emily", $"Chào {farmer},^^Cảm ơn cậu lần nữa vì những viên đá quý tuyệt đẹp.^Chúng rất hợp với công việc điều chỉnh năng lượng của tôi!^Tôi muốn cảm ơn cậu bằng món quà đặc biệt này. Mong cậu sẽ tạo ra những thứ thật tuyệt với nó!^^-Emily", ""),
        "DemetriusReward" => ("Lời cảm ơn của Demetrius", $"Chào {farmer},^^Cảm ơn cậu đã giúp chuyện cá.^Thiên nhiên thường tự giữ được cân bằng, nhưng đôi khi yếu tố nhân tạo có thể làm nó lệch đi.^^Tôi gửi kèm một bản thiết kế trong tạp chí khoa học, có thể cậu sẽ thấy thú vị.^^-Demetrius", "big_craftable_239"),
        "gusGiantOmelet" => ("Trứng tráng trứ danh của Gus", $"Chào {farmer},^^Cảm ơn vì số trứng.^Lòng đỏ trông tuyệt quá... Tôi nghĩ đây sẽ là món trứng tráng ngon nhất từ trước đến giờ!^^Hãy nhận món quà này nhé.^^-Gus", ""),
        "WizardReward" => ("Khám phá của Pháp sư", "Mẫu vật ngươi giao đã cho ta hiểu sâu hơn về cách hoạt động của những sinh vật tàn ác mà chúng ta gọi là 'quái vật'.^^Ta đã pha chế một thứ cồn thuốc nồng nặc khiến chúng mê mẩn. Hãy dùng nó cẩn thận...^^   -M. Rasmodius, Pháp sư", "object_879"),
        "WizardReward2" => ("Đột phá của Pháp sư", "Nhờ ngoại chất ngươi giao, ta đã đạt được đột phá lớn trong lĩnh vực kỹ thuật huyền bí.^^Gửi kèm là bản thiết kế của một cỗ máy rất hữu dụng...^^   -M. Rasmodius, Pháp sư", "big_craftable_238"),
        "ClintReward" => ("Lời cảm ơn của Clint", "Ừm, chào cậu...^Cảm ơn vì đã giúp tôi dọn đám quái vật đó.^^Tôi không sợ chút nào đâu! ...Nhưng hầm mỏ sẽ an toàn hơn cho mọi người khác... nhỉ?^^Cậu cầm bản thiết kế này đi. (Mong là nó không làm tôi mất việc...)^^   -Clint, thợ rèn", "big_craftable_182"),
        "ClintReward2" => ("Lời cảm ơn khác của Clint", "Ừm, chào cậu...^Cảm ơn vì đã giúp tôi dọn thêm quái vật.^^Lần sau có lẽ tôi sẽ tự lo... nếu có thời gian!^^Cậu cầm món này đi. Tôi tìm thấy nó ở phòng sau...^^   -Clint, thợ rèn", ""),
        "linusTrashCleanup" => ("Lời cảm ơn của Linus", $"Chào {farmer},^^Cảm ơn cháu đã giúp ta dọn dẹp quanh thung lũng.^Nước trông sạch hơn nhiều rồi. Ta nghĩ ai cũng sẽ trân trọng điều đó. Ta thì chắc chắn rồi.^Thay lời cảm ơn, ta muốn dạy cháu cách tự trồng sợi. Mong là nó có ích.^^-Linus", "object_885"),
        "georgeGifts" => ("Thư cảm ơn của Evelyn", $"{farmer} thân mến,^^Cảm ơn cháu rất nhiều vì những cây tỏi tây. Trông chúng tươi ngon quá. George sẽ thích lắm.^^Hôm nay bà sẽ làm ông ấy bất ngờ với 12 món quà nhỏ gói cẩn thận (nhờ cháu cả đấy!). Nếu muốn có mặt thì cháu ghé qua nhé!^^-Evelyn^^Tái bút: Cháu nhận món quà này nhé. Bà nghĩ cháu sẽ thích!", ""),
        "robinResource" => ("Cuộc đua nguyên liệu của Robin", $"Chào {farmer},^^Chúc mừng cậu đã hoàn thành thử thách nho nhỏ của tôi. Tôi nể đấy!^^Để thưởng thêm, tôi gửi kèm bản thiết kế của một loại rương mới. Chúc cậu vui!^^-Robin^^^^Tái bút: Giờ cậu có cả đống nguyên liệu nằm đó rồi, sao không ghé qua đặt tôi xây gì đó?", "big_craftable_232"),
        "CarolineTea" => ("Trà của Caroline", $"{farmer} thân mến,^^Cảm ơn cậu đã ghé phòng nắng của tôi hôm qua. Bình thường tôi toàn uống trà một mình, có cậu cùng ngồi thật là vui!^^Tôi gửi kèm hướng dẫn trồng và pha trà. Không cần vội đâu, nhưng nếu cậu trồng được thì nhớ mang cho tôi một tách nhé!^^-Caroline", "object_251"),
        "guntherBones" => ("Thư của Gunther", $"Chào {farmer},^^Cảm ơn vì số xương. Tôi có khối thứ để phân loại đây! Nghĩ mà xem, mỗi mảnh từng thuộc về một cơ thể sống, biết thở trong quá khứ. Thật mê hoặc.^^Hãy nhận công thức chế tạo độc đáo này thay cho quà cảm ơn!^^-Gunther", "big_craftable_90"),
        _ => (letter, "", "")
    };
}
