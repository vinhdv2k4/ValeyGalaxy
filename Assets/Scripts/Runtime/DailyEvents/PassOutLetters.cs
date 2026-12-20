using System;

/// <summary>
/// Data/mail "passedOut1" to "passedOut4": the morning after passing out away from home, whoever found the farmer
/// writes (Farmer.performPassoutWarp). The server picks the letter and takes the gold.
/// </summary>
internal static class PassOutLetters
{
    private const string Joja = "passedOut1", Linus = "passedOut2", Harvey = "passedOut3", Marlon = "passedOut4";

    internal static OnlinePassOutLetter[] Waiting(OnlineGameSnapshot snapshot) =>
        snapshot?.passOutLetters ?? Array.Empty<OnlinePassOutLetter>();

    /// <summary>The letter's title (after "[#]").</summary>
    internal static string Title(OnlinePassOutLetter letter) => letter.mail switch
    {
        Joja => letter.goldLost > 0 ? "Hóa đơn Joja" : "Thông báo theo luật định",
        Harvey => letter.goldLost > 0 ? "Thư từ phòng khám của bác sĩ Harvey" : "Dịch vụ y tế miễn phí của Harvey",
        Marlon => "Lời nhắn của Marlon",
        _ => "Lời nhắn của Linus"
    };

    internal static void Open(OnlineGameState online, OnlinePassOutLetter letter, Action refreshMailbox)
    {
        if (online == null) return;
        online.ReadPassOutLetter(letter.day, error =>
        {
            refreshMailbox?.Invoke();
            if (error != null) NpcConversation.ShowNotice(error);
            else NpcConversation.ShowLetter(Body(letter, StartupSession.Farmer?.name ?? "bạn"), false, null);
        });
    }

    private static string Body(OnlinePassOutLetter letter, string farmer) => letter.mail switch
    {
        Joja => $"Kính gửi {farmer},^Đêm qua, một nhân viên của Joja đã phát hiện bạn nằm bất tỉnh. Một đội y tế đã được " +
            "cử đến để đưa bạn về nhà an toàn.^Chúng tôi rất mừng vì bạn không sao!^^" +
            (letter.goldLost > 0
                ? $"(Bạn đã bị tính phí {letter.goldLost}g cho dịch vụ này)"
                : "Vì bạn không có tiền, theo luật chúng tôi buộc phải cung cấp dịch vụ này miễn phí.") +
            "^^-Morris^Đại diện Chăm sóc Khách hàng của Joja",
        Harvey => $"{farmer},^Đêm qua có người đã đưa bạn đến phòng khám. Bạn bị ngất vì kiệt sức!^Bạn phải biết tự chăm sóc " +
            "bản thân hơn và đi ngủ đúng giờ.^" +
            (letter.goldLost > 0
                ? $"Tôi đã tính phí {letter.goldLost}g để trang trải chi phí y tế của bạn."
                : "Vì bạn không có tiền, tôi đã chữa trị miễn phí cho bạn.") +
            "^^-Bác sĩ Harvey",
        Marlon => $"{farmer}, ^^Ta tìm thấy cháu nằm úp mặt trong bùn lúc đi tuần vào 3 giờ sáng.^^Lần sau nhớ cố về nhà " +
            "sớm hơn một chút nhé!^^     -Marlon",
        _ => $"{farmer}, ^Cháu may lắm mới được ta tìm thấy đêm qua! Cháu nằm bất tỉnh, còn có kẻ đang lục túi cháu. Ta không " +
            "biết hắn đã lấy mất bao nhiêu tiền... hắn bỏ chạy ngay khi ta lại gần. Hãy cẩn thận hơn nhé!^^-Linus"
    };
}
