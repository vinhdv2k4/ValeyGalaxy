using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// "Bí mật của Người Giữ Mạch" (docs/grandpa-story.vi.md). Each villager kept one of grandpa's
/// keepsakes and hands it over at 8 hearts (the server decides, GrandpaSecret). Holding a keepsake
/// and right-clicking reads its memory; once every keepsake is collected the last reading opens the
/// Night Without a Moon and its choice between the good and the bad ending.
/// </summary>
internal static class GrandpaStory
{
    private const string Prefix = "keepsake_";
    private const string GrandpaSpeaker = "Grandpa";

    private sealed class Keepsake
    {
        public readonly string Npc, Name;
        public readonly int Icon;
        public readonly string[] Handoff, Memory;

        public Keepsake(string npc, string name, int icon, string[] handoff, string[] memory)
        {
            Npc = npc; Name = name; Icon = icon; Handoff = handoff; Memory = memory;
        }
    }

    // Arc 1: the surveyor who woke the land. Arc 2: the Hungry Year. Arc 3: the Keeper's life.
    // Arc 4: the child in the roots (who the farmer really is). Arc 5: his last message.
    private static readonly Keepsake[] Keepsakes =
    {
        // ── Hồi 1: Người khảo sát đánh thức đất ──
        new("George", "Mũ thợ mỏ móp méo", 112,
            new[] { "Hừm. Ông cháu dặn ta: \"Khi nào nó thật sự là người của làng, hãy đưa nó cái này.\"", "Ta già rồi, không nói được nhiều. Cầm lấy." },
            new[] { "Năm mươi hai năm trước, Ông Hòa là đốc công của mỏ đá. Ông nội khi ấy còn là một kỹ sư khảo sát trẻ, được công ty khai khoáng trên thành phố cử xuống.",
                    "Máy đo của ông báo dưới ngọn đồi phía tây — nơi bây giờ là trang trại — có thứ gì đó \"đang thở\". Cả đội cười ông. Ông vẫn cho khoan.",
                    "Đêm hôm đó, mũi khoan rút lên quấn đầy rễ cây. Những sợi rễ chảy ra thứ nhựa xanh, ấm như máu. Và cả thung lũng nghe thấy tiếng hát vọng lên từ lòng đất." }),
        new("Evelyn", "Khăn tay thêu hoa cúc", 106,
            new[] { "Cháu ngoan... bà giữ cái này hơn năm mươi năm rồi.", "Ông cháu bảo bà: \"Đừng giặt nó. Mùi đất trên đó là thứ duy nhất còn lại của đêm ấy.\"" },
            new[] { "Bà Cúc là người băng bó cho ông nội sau đêm khoan. Hai bàn tay ông bỏng thành những vết hằn hình rễ cây, và không bao giờ lành.",
                    "Suốt ba ngày sốt mê man, ông chỉ lặp lại một câu: \"Tôi nghe thấy nó. Nó đói. Nó đói lắm.\"",
                    "Khi tỉnh dậy, đôi mắt ông đã đổi màu — từ nâu sang xanh lá non." }),
        new("Clint", "Mũi khoan hóa đá", 115,
            new[] { "Cha tôi để lại cái này. Ông ấy bảo phải giữ nó cho tới khi cháu ông Kiên quay về.", "Tôi đã thử nung nó. Lửa lò rèn không làm nó nóng thêm được độ nào." },
            new[] { "Đó là đầu mũi khoan của đêm định mệnh. Thép không hề gỉ, nhưng bị những vân đá xanh mọc xuyên qua như mạch máu.",
                    "Đã năm mươi năm, nó vẫn ấm như vừa được rút ra khỏi lòng đất.",
                    "Áp nó vào tai, bạn nghe thấy một nhịp đập rất chậm. Thịch... Thịch..." }),
        new("Demetrius", "Sổ đo địa chấn", 102,
            new[] { "Tôi tìm thấy cuốn sổ này trong kho lưu trữ của làng. Chữ ký trên bìa là của ông bạn.", "Về mặt khoa học, những số liệu này là không thể. Nhưng tôi đã tự kiểm chứng. Chúng đúng." },
            new[] { "Ông nội đã đo nhịp rung của thung lũng trong suốt năm mươi năm. Mỗi ngày, mặt đất \"đập\" đúng một lần, vào lúc rạng đông.",
                    "Nhịp đập yếu dần đều mỗi năm. Trang cuối cùng là một đường thẳng kéo về tương lai, với dòng chữ run rẩy:",
                    "\"Năm nhịp đập dừng hẳn cũng là năm đứa trẻ tròn hai mươi lăm tuổi. Cầu cho nó về kịp.\"" }),
        new("Lewis", "Tờ khế ước bị xé đôi", 79,
            new[] { "Đây là tài liệu mật nhất ta từng giữ khi làm trưởng làng.", "Ông cháu bắt ta thề không cho ai xem. Nhưng cháu... cháu không phải \"ai\" nữa rồi." },
            new[] { "Ông nội đã mua mảnh đất trang trại với giá đúng một đồng xu, từ gia đình của \"bà Mạ\" — người phụ nữ sống trên đồi tây trước ông.",
                    "Khế ước có hai điều khoản viết tay: \"Người mua không bao giờ được rời khỏi mảnh đất này quá bảy ngày\" và \"Không bao giờ được đào sâu hơn một sải tay\".",
                    "Phần chữ ký của bà Mạ không phải mực. Đó là một chiếc lá ép, gân lá vẫn còn phát sáng mờ mờ." }),
        new("Linus", "Sáo xương", 119,
            new[] { "Ông ấy và ta là hai kẻ duy nhất thức trắng trong rừng.", "Ông dạy ta thổi khúc này. Ông bảo: \"Khi tôi đi rồi, hãy thổi cho đất nghe, để nó ngủ thêm một chút.\"" },
            new[] { "Những đêm trăng khuyết, ông nội ngồi ở bìa rừng và thổi một khúc sáo không ai trong làng biết.",
                    "Mộc kể: mỗi lần tiếng sáo vang lên, những vết nứt trên đường mòn khép lại, và cây cối thôi rì rào.",
                    "Ông gọi đó là \"ru Mạch\". Ông bảo dưới thung lũng có một thứ đang ngủ, và nó không được phép tỉnh dậy vì đói." }),

        // ── Hồi 2: Năm Đói ──
        new("Marnie", "Chuông đồng của đàn bò", 113,
            new[] { "Mẹ cô kể chuyện này mỗi mùa đông, cho tới tận ngày bà mất.", "Cái chuông là của con bò duy nhất sống sót năm ấy. Cháu giữ lấy nhé." },
            new[] { "Một năm sau đêm khoan là \"Năm Đói\". Trong một đêm, cỏ khắp thung lũng chuyển sang màu tro. Đàn bò của gia đình Nga chết gần hết.",
                    "Người ta thấy ông nội gánh nước từ con suối trên núi xuống tưới cho từng thửa ruộng — ngày nào cũng thế, suốt một năm, chẳng nói với ai một lời.",
                    "Nơi nào ông tưới, cỏ mọc lại. Nơi nào ông không đến kịp, đất nứt toác như bị cắn." }),
        new("Willy", "Mỏ neo nhỏ", 117,
            new[] { "Cha ta đã câu được thứ này lên vào cái đêm ông nội cháu chèo thuyền ra biển.", "Ông ấy dặn đừng bao giờ thả nó xuống nước lần nữa." },
            new[] { "Năm Đói, nước biển rút ra xa ba trăm thước. Cá bỏ đi hết. Cảng làng chỉ còn bùn.",
                    "Một đêm không trăng, cha của Hải thấy ông nội chèo thuyền ra khơi, ôm theo một thứ phát ánh sáng xanh, rồi thả nó xuống lòng biển. Ông thì thầm: \"Tôi trả lại.\"",
                    "Sáng hôm sau, sóng đã về. Và ông nội có thêm một sợi tóc bạc trên đầu — dù năm ấy ông mới ba mươi tuổi." }),
        new("Gus", "Sổ ghi nợ của quán", 102,
            new[] { "Quán này mở được tới giờ là nhờ ông cháu. Tôi chưa từng được nói lời cảm ơn.", "Cuốn sổ này... trang cuối có tên một người mà tôi nghĩ cháu nên biết." },
            new[] { "Năm Đói, không ai trong làng trả nổi một bữa ăn. Rồi một buổi sáng, mọi khoản nợ trong sổ đều được xóa sạch.",
                    "Người trả nợ để lại những đồng vàng sần sùi, còn dính đất ẩm, và ký tên: \"Người Gieo Hạt\".",
                    "Phúc chỉ biết đó là ông nội khi thấy vết hằn hình rễ cây trên bàn tay đặt tiền lên quầy." }),
        new("Pierre", "Hạt giống không tên", 114,
            new[] { "Cha tôi bảo đây là món hàng không bao giờ được bán.", "Ông cháu nói nó \"đang đợi chủ\". Tôi nghĩ... chủ của nó là cháu." },
            new[] { "Giữa Năm Đói, ông nội mang đến cửa hàng một bao hạt giống. Chúng nảy mầm trên nền đất chết, khi không còn thứ gì mọc nổi.",
                    "Cả thung lũng sống sót nhờ bao hạt ấy. Chỉ còn một hạt cuối cùng không bao giờ nảy mầm.",
                    "Khi bạn cầm nó lên, hạt giống khẽ ấm lên — như đang nhận ra bạn." }),
        new("Jodi", "Kẹp tóc trắng", 104,
            new[] { "Đây là kẹp tóc của chị gái tôi, bé Mây.", "Năm Đói, chị ấy mất tích ba ngày. Ông cháu là người đưa chị ấy về." },
            new[] { "Bé Mây đi lạc gần cái giếng cũ trên đồi tây. Ba ngày sau, người ta thấy bé ngủ say dưới gốc cây cổ thụ, tóc trắng như cước.",
                    "Tỉnh dậy, bé chỉ nói: \"Có cái miệng rất to dưới đất muốn ăn con. Ông Kiên bảo nó ăn ông thay con.\"",
                    "Từ ngày đó, ông nội già đi nhanh hơn bất kỳ ai trong làng." }),
        new("Kent", "Huy hiệu bạc", 125,
            new[] { "Hồi đó tôi còn bé, nhưng tôi nhớ như in.", "Ông cháu đã đứng chắn trước cả một đoàn xe. Một mình. Huy hiệu này rơi ra từ áo của một gã lính hôm đó." },
            new[] { "Khi biết dưới thung lũng có \"thứ gì đó\", công ty khai khoáng đưa máy móc và người có súng tới, định đào mở cả ngọn đồi.",
                    "Ông nội đứng chắn trước cổng trang trại. Không ai biết ông đã nói gì. Chỉ biết rằng sáng hôm sau, cả đoàn xe đã quay đầu.",
                    "Hùng nhớ nhất là đôi mắt của ông lúc ấy: không phải mắt người, mà sáng xanh như đom đóm." }),

        // ── Hồi 3: Người Giữ Mạch ──
        new("Robin", "Bản vẽ ngôi nhà", 79,
            new[] { "Cha cô là người dựng ngôi nhà trong trang trại.", "Có một phần trong bản vẽ mà cha cô không bao giờ chịu giải thích. Cháu xem đi." },
            new[] { "Bên dưới sàn nhà trang trại là một căn phòng tròn không có cửa ra vào.",
                    "Tám cột gỗ chạm hình người đứng thành vòng tròn quanh một khoảng đất trống. Ghi chú bên lề: \"Một người không đủ. Nhưng tôi chỉ có một mình.\"",
                    "Ở giữa vòng tròn, ông nội vẽ một ngọn đèn nhỏ." }),
        new("Leah", "Bức ký họa than chì", 79,
            new[] { "Tôi tìm thấy tập ký họa này kẹp trong một cuốn sách cũ ở thư viện.", "Nét vẽ run, nhưng... đầy yêu thương. Nó thuộc về bạn." },
            new[] { "Bức vẽ một hình người cao lớn, thân làm bằng rễ cây, tay cầm một ngọn đèn. Bên dưới ghi: \"Bà Mạ — người Giữ Mạch trước tôi.\"",
                    "Trang tiếp theo vẽ chính ông nội, cũng cầm ngọn đèn ấy. Rễ cây đã mọc lên tới vai ông.",
                    "Trang cuối để trống. Chỉ có một dòng: \"Đừng để đứa trẻ trở thành bức vẽ thứ ba.\"" }),
        new("Elliott", "Bản thảo dang dở", 102,
            new[] { "Ông cháu từng gửi tôi đọc vài vần thơ. Ông viết hay hơn tôi nhiều.", "Bài cuối cùng ông chưa viết xong. Có lẽ ông muốn cháu viết nốt." },
            new[] { "\"Mỗi mùa ta trả một năm đời / Để đất nhớ cách nở hoa / Mỗi đêm ta thắp một ngọn đèn / Để bóng tối nhớ rằng nó no.\"",
                    "Tùng tính lại tuổi của ông: năm sáu mươi, trông ông như người chín mươi. Ông đã dùng chính tuổi thọ của mình để \"trả\" cho đất.",
                    "Vần cuối bị gạch xóa nhiều lần. Chỉ còn đọc được: \"...cháu ơi, đừng trả bằng cách của ông.\"" }),
        new("Harvey", "Bệnh án viết tay", 79,
            new[] { "Đây là hồ sơ của vị bác sĩ trước tôi. Tôi đã đọc nó cả trăm lần.", "Về mặt y học, ông của bạn đáng lẽ đã mất từ ba mươi năm trước." },
            new[] { "\"Bệnh nhân Kiên: mạch đập một lần mỗi phút. Không phải nhịp tim người. Trùng khớp hoàn toàn với nhịp rung địa chấn của thung lũng.\"",
                    "\"Bệnh nhân từ chối điều trị. Bệnh nhân nói: 'Nếu tim tôi ngừng, đất sẽ ngừng theo. Tôi là cái khóa, bác sĩ ạ.'\"",
                    "Ở cuối bệnh án, có ai đó viết thêm bằng bút chì: \"Ổ khóa nào rồi cũng cần một chiếc chìa.\"" }),
        new("Emily", "Mảnh vải dệt chỉ xanh", 104,
            new[] { "Kỳ lạ lắm... Từ ngày mình chuyển đến đây, đêm nào mình cũng mơ cùng một giấc mơ.", "Trong mơ, có người nhờ mình dệt mảnh vải này để trao cho bạn." },
            new[] { "Trong giấc mơ của Ngân, một ông lão ngồi khâu những sợi rễ vào lòng đất bằng một sợi chỉ xanh phát sáng.",
                    "Ông nói: \"Cháu là người có đôi tay khéo. Hãy dệt cái này cho đứa trẻ có đôi mắt màu lá.\"",
                    "Mảnh vải ấm lên khi bạn chạm vào. Hoa văn trên đó là bản đồ — mọi con đường trong thung lũng đều dẫn về trang trại." }),
        new("Caroline", "Ấm trà sứt mẻ", 461,
            new[] { "Ông cháu đến uống trà với cô mỗi chiều thứ Năm, suốt hai mươi năm.", "Đây là cái ấm ông vẫn dùng. Cô không nỡ để ai khác dùng nó." },
            new[] { "Ông nội ít khi nói về bản thân. Nhưng có một chiều mưa, ông kể với Hạnh:",
                    "\"Tôi đã đánh thức thứ không nên đánh thức. Bà Mạ đã chết để nhốt nó lại. Giờ tôi là cái khóa thay bà.\"",
                    "\"Hạnh biết điều tôi sợ nhất không? Không phải chết. Mà là thứ dưới kia sẽ đòi người tiếp theo.\"" }),
        new("Pam", "Vé xe buýt cuối cùng", 79,
            new[] { "Cô chưa từng kể với ai chuyến xe đêm hôm đó.", "Cô nghĩ... cô nên kể với cháu. Hơn ai hết." },
            new[] { "Hai mươi lăm năm trước, Loan lái chuyến xe đêm cuối cùng lên thành phố. Hành khách duy nhất là ông nội.",
                    "Trong tay ông là một cái bọc nhỏ, phát ra ánh sáng xanh mờ mờ. Cả chuyến đi, ông hát ru cái bọc ấy.",
                    "Sáng hôm sau, ông trở về một mình. Loan chưa bao giờ thấy một người đàn ông khóc nhiều như vậy." }),
        new("Sandy", "Hũ cát phát sáng", 118,
            new[] { "Ông cháu từng băng qua sa mạc để tìm chị đấy, cưng.", "Ông hỏi chị một câu mà chị không trả lời được. Nhưng sa mạc thì trả lời được." },
            new[] { "Ông nội đi tìm một cách để phá bỏ vòng lặp của Người Giữ Mạch — để không ai phải trở thành \"cái khóa\" nữa.",
                    "Tại ngôi đền đổ nát giữa sa mạc, một giọng nói trả lời ông: \"Một trái tim không thể giữ cả một mạch đất. Nhưng một ngôi làng thì có thể.\"",
                    "Ông đã không hiểu câu ấy. Ông cứ ngỡ \"ngôi làng\" nghĩa là phải hy sinh thêm người." }),

        // ── Hồi 4: Đứa trẻ trong rễ cây ──
        new("Penny", "Sổ điểm danh cũ", 102,
            new[] { "Mình tìm thấy cuốn sổ này khi dọn kho trường học.", "Có một tên học sinh bị tẩy đi... và mình nghĩ đó là tên bạn." },
            new[] { "Hai mươi lăm năm trước, có một đứa trẻ được ghi danh vào lớp mẫu giáo của làng — chỉ trong ba ngày.",
                    "Ô \"phụ huynh\" ghi: \"Kiên (người giám hộ)\". Ô \"nơi sinh\" ghi: \"Gốc cây, đồi tây\". Rồi cả dòng bị tẩy trắng.",
                    "Kẹp giữa trang là một bức vẽ bằng sáp màu: một mặt trời màu xanh lá, và một ông lão đứng dưới gốc cây." }),
        new("Maru", "Bản đồ sao", 108,
            new[] { "Mình đã so bản đồ sao này với dữ liệu thiên văn. Nó chính xác tuyệt đối.", "Đêm được đánh dấu trên đó... trùng với ngày sinh của bạn." },
            new[] { "Ông nội vẽ lại bầu trời của một đêm không trăng. Ngay trên đỉnh đồi tây là một sao chổi màu xanh lá.",
                    "Ghi chú: \"Đêm Mạch đập mạnh nhất trong năm mươi năm. Gốc cây cổ thụ tách đôi. Bên trong có tiếng khóc.\"",
                    "Ngày tháng ghi ở góc bản đồ trùng khớp với ngày sinh trong giấy tờ của bạn." }),
        new("Haley", "Tấm ảnh mờ", 742,
            new[] { "Mẹ mình chụp tấm này bằng chiếc máy ảnh cũ. Mình đã giữ nó từ hồi bé.", "Mình chưa bao giờ hiểu nó... cho tới khi gặp bạn." },
            new[] { "Tấm ảnh chụp ông nội đang bế một đứa bé dưới gốc cây cổ thụ. Rễ cây quấn quanh đứa bé như một tấm chăn.",
                    "Đôi mắt đứa bé phát sáng màu xanh lá non — đúng màu mắt của ông sau đêm khoan.",
                    "Mặt sau tấm ảnh, nét chữ của ông: \"Mạch Đất đã sinh ra người kế vị của nó. Nhưng tôi sẽ không trao đứa bé cho nó.\"" }),
        new("Alex", "Quả bóng da sờn", 790,
            new[] { "Ông bà tôi từng trông một đứa bé suốt một tuần, hồi xưa lắm.", "Bà bảo đây là đồ chơi của đứa bé đó. Tôi nghĩ bà muốn tôi đưa nó cho bạn." },
            new[] { "Ông Hòa và Bà Cúc từng trông giúp ông nội một đứa bé trong một tuần.",
                    "Bà Cúc kể: đứa bé đi tới đâu, cỏ non mọc lên tới đó. Nó khóc thì trời đổ mưa. Nó cười thì hoa nở trái mùa.",
                    "Đến ngày thứ bảy, mặt đất dưới nhà rung lên từng hồi, như có ai đang gõ cửa từ bên dưới. Ông nội đến đón đứa bé đi ngay trong đêm." }),
        new("Abigail", "Búp bê rơm", 126,
            new[] { "Tớ tìm thấy nó sâu trong hang mỏ, ở một chỗ không ai đến được.", "Có tên cậu khắc trên lưng nó. Và một lá thư bọc sáp." },
            new[] { "Một con búp bê rơm được bọc trong lớp sáp ong. Trên lưng khắc tên của bạn — nét khắc của một người tay run.",
                    "Lá thư kèm theo viết: \"Để nếu cháu quay về, cháu biết rằng cháu từng được yêu, trước cả khi cháu biết mình là ai.\"",
                    "Bên trong con búp bê là một nhúm đất từ trang trại. Nó vẫn còn ấm." }),
        new("Sebastian", "Băng cassette cũ", 108,
            new[] { "...Tôi tìm thấy cuộn băng này trong đống đồ cũ ở tầng hầm. Tôi đã lỡ nghe nó.", "Xin lỗi. Nhưng cậu cần nghe nó hơn tôi." },
            new[] { "Tiếng rè rè. Rồi giọng ông nội, khàn đặc:",
                    "\"Cháu à. Cháu không mang dòng máu của ông. Cháu là hạt mầm của Mạch Đất — sinh ra để trở thành Người Giữ Mạch tiếp theo, như ông, như bà Mạ.\"",
                    "\"Ông đã gửi cháu lên thành phố, đặt cho cháu một cái tên, một gia đình, một cuộc đời bình thường. Để nó không tìm thấy cháu. Hãy tha thứ cho ông vì đã nói dối.\"" }),
        new("Sam", "Bản nhạc ru", 123,
            new[] { "Ê, nghe nè. Bài này ban nhạc tụi mình hay chơi, nhưng không ai biết ai sáng tác.", "Cho tới khi tụi mình tìm thấy bản gốc. Có tên ông của cậu." },
            new[] { "Đó là khúc hát ru ông nội đã hát trên chuyến xe đêm năm ấy.",
                    "Lời bài hát: \"Ngủ đi hạt nhỏ, ngủ đi con / Đất không đòi được đứa trẻ có người thương.\"",
                    "Khi Tú chơi bài này lần đầu ở quảng trường, đất trên trang trại phát sáng suốt một đêm. Không ai hiểu vì sao — trừ bạn, bây giờ." }),

        // ── Hồi 5: Lời nhắn cuối ──
        new("Shane", "Đèn bão cũ", 125,
            new[] { "Nghe có vẻ điên, nhưng... tôi thấy ông cậu. Sau khi ông mất.", "Ông đưa tôi cái đèn này và hỏi một câu. Tôi nghĩ câu đó dành cho cậu." },
            new[] { "Một đêm say khướt, Sơn lạc vào trang trại hoang. Bên cái giếng cũ, ông nội đứng đó, cầm một ngọn đèn bão, người trong suốt như sương.",
                    "Ông hỏi: \"Nó về chưa?\" Sơn lắc đầu. Ông gật đầu, rồi đưa cái đèn cho Sơn: \"Khi nó về, đưa nó cái này. Bảo nó: ông vẫn đang giữ cửa.\"",
                    "Ngọn đèn không có dầu. Vậy mà nó vẫn le lói một ánh xanh nhỏ." }),
        new("Vincent", "Viên bi xanh", 114,
            new[] { "Ông râu bạc ở dưới giếng cho em viên bi này đó!", "Ông bảo em đưa cho anh chị. Ông còn nói... ông nhớ anh chị lắm." },
            new[] { "Bin kể, có một ông râu bạc hay ngồi dưới đáy giếng trang trại, chơi bi một mình.",
                    "Ông bảo Bin: \"Viên bi này là một giọt Mạch Đất. Khi gom đủ những giọt của cả làng, đứa trẻ sẽ thấy được cánh cửa.\"",
                    "Viên bi xanh trong vắt. Nhìn sâu vào trong, bạn thấy một căn phòng tròn với tám cột gỗ." }),
        new("Jas", "Vòng hoa cúc dại", 277,
            new[] { "Ông trong giấc mơ của em bảo em kết vòng hoa này cho anh chị.", "Ông còn nhắn một câu. Em học thuộc lòng rồi nè!" },
            new[] { "Bông kể: trong mơ, có một ông lão hiền lắm, ngồi dưới gốc cây lớn, dạy Bông kết vòng hoa.",
                    "Ông dặn Bông nhắn lại: \"Bảo cháu ta: đừng làm như ta. Đừng gánh một mình.\"",
                    "Vòng hoa đã héo, nhưng mỗi khi bạn đặt nó xuống đất, cỏ quanh đó lại xanh lên." }),
    };

    private static readonly string[] Finale =
    {
        "Tất cả kỷ vật trong túi bạn đồng loạt phát sáng. Mặt đất dưới chân rung lên — một nhịp, rồi tắt lịm.",
        "Đêm ấy không có trăng. Bạn đi theo ánh sáng xuống căn phòng tròn dưới sàn nhà. Tám cột gỗ. Và ở giữa, một ngọn đèn đang lụi dần.",
        "Bên cạnh ngọn đèn là ông nội — trong suốt như sương, rễ cây quấn tới tận ngực. Ông mỉm cười: \"Cháu về rồi.\"",
        "Ông kể hết: Mạch Ngàn Mùa là trái tim của thung lũng. Dưới nó là Kẻ Ăn Mùa — cơn đói không đáy mà đêm khoan năm xưa đã đánh thức.",
        "Ông đã dùng hết tuổi thọ của mình để giữ cửa. Ông chết, nhưng hồn ông vẫn ở lại làm ổ khóa. Và ổ khóa ấy sắp vỡ.",
        "Rồi một giọng khác vang lên từ bóng tối — giọng của chính ông nội, nhưng lạnh và rỗng: \"Hạt mầm. Phá phong ấn đi. Ta sẽ trả ông ngươi lại — bằng xương bằng thịt, ấm áp như xưa.\"",
        "Ông nội lắc đầu thật chậm: \"Đừng nghe nó. Nhưng cũng đừng làm như ông. Sa mạc đã nói đúng: một trái tim không giữ nổi cả mạch đất.\"",
        "Mỗi kỷ vật là một người đã thương bạn như người nhà. Bạn hiểu ra những gì ông chưa từng hiểu.",
    };

    private static readonly string[] GoodEnding =
    {
        "Bạn đặt từng kỷ vật quanh tám cột gỗ. Từng kỷ vật thắp lên một ngọn lửa xanh — và ở ngoài kia, cả thung lũng cùng thức giấc trong một giấc mơ chung.",
        "Ông Hòa, Bà Cúc, Lộc, Linh, Bông nhỏ... mọi người cùng mơ thấy mình đang cầm một ngọn đèn, đứng thành một vòng tròn quanh trang trại.",
        "Phong ấn không còn là một ổ khóa. Nó là một vòng tay. Kẻ Ăn Mùa gào lên lần cuối, rồi chìm vào giấc ngủ — không còn đói nữa, vì cả ngôi làng đã cùng nhau no đủ.",
        "Rễ cây buông khỏi người ông nội. Ông nhẹ bẫng, tan thành những hạt giống sáng lấp lánh. \"Ông tự hào về cháu. Mùa này... là của cháu.\"",
        "Sáng hôm sau, cả thung lũng nở hoa trái mùa. Bạn là Người Giữ Mạch mới — nhưng không bao giờ phải giữ một mình.",
        "GOOD END — \"Mùa Ngàn Hoa\". (Tình cảm của bạn với mọi người trong làng tăng thêm 2 tim.)",
    };

    private static readonly string[] BadEnding =
    {
        "Bạn đập vỡ ngọn đèn. Tiếng thủy tinh vỡ vang lên như một tiếng cười.",
        "Bóng tối trào lên, ấm áp và ngọt ngào. Khi nó rút đi, ông nội đang đứng trước mặt bạn — bằng xương bằng thịt, má hồng hào, mỉm cười.",
        "Nhưng ông không chớp mắt. Không bao giờ chớp mắt.",
        "Những ngày sau, vàng mọc lên khỏi mặt đất như cỏ dại. Còn sắc màu của thung lũng thì nhạt dần. Dân làng chào bạn bằng ánh mắt của người lạ, như thể một phần ký ức về bạn đã bị ăn mất.",
        "Mỗi tối, \"ông\" ngồi ngoài hiên nhà, nhìn về phía cánh đồng, và khẽ hỏi: \"Mùa sau... ngon không cháu?\"",
        "BAD END — \"Mùa Câm\". (Bạn nhận 20.000g, nhưng tình cảm với mọi người trong làng giảm 4 tim.)",
    };

    private static Keepsake Find(string itemId) =>
        itemId != null && itemId.StartsWith(Prefix, StringComparison.Ordinal)
            ? Array.Find(Keepsakes, keepsake => keepsake.Npc == itemId.Substring(Prefix.Length)) : null;

    private static Sprite Icon(Keepsake keepsake) =>
        ItemData.CreateAtlasSprite(Resources.Load<Texture2D>("Maps/springobjects"), keepsake.Icon);

    private static List<NpcDialoguePage> Pages(IEnumerable<string> lines, int portrait = 0)
    {
        string farmer = StartupSession.Farmer?.name ?? "cháu";
        return lines.Select(line => new NpcDialoguePage(line.Replace("@", farmer), portrait)).ToList();
    }

    /// <summary>The bag item for a keepsake id ("keepsake_Lewis"), or null.</summary>
    internal static ItemData ResolveKeepsake(string id)
    {
        Keepsake keepsake = Find(id);
        if (keepsake == null) return null;
        var item = ScriptableObject.CreateInstance<ItemData>();
        item.itemId = id;
        item.displayName = keepsake.Name;
        item.maxStackSize = 1;
        item.kind = PlayerItemKind.Material;
        item.icon = Icon(keepsake);
        return item;
    }

    /// <summary>The talk that reached 8 hearts: the villager hands the keepsake over after their line.</summary>
    internal static IEnumerator PresentOffer(OnlineGameState online, OnlineKeepsakeOffer offer)
    {
        Keepsake keepsake = Find(offer?.itemId);
        if (keepsake == null) yield break;
        while (NpcConversation.IsOpen) yield return null;
        if (!offer.received)
        {
            NpcConversation.ShowPages(offer.npc, Pages(new[]
            {
                "Tôi có một thứ ông của bạn nhờ giữ hộ... nhưng túi của bạn đầy rồi.",
                "Dọn bớt một ô rồi quay lại nói chuyện với tôi nhé."
            }));
            yield break;
        }
        NpcConversation.ShowPages(offer.npc, Pages(keepsake.Handoff, 1));
        while (NpcConversation.IsOpen) yield return null;
        string message = $"Bạn nhận được \"{keepsake.Name}\" từ {NpcNames.Of(offer.npc)}!";
        const string hint = "Cầm kỷ vật trên tay rồi nhấn chuột phải để đọc ký ức của ông.";
        var controller = online != null ? online.GetComponent<NetworkPlayerController>() : null;
        if (controller != null) controller.PresentReward(Icon(keepsake), message, followUp: hint);
        else NpcConversation.ShowNotice(message + "\n" + hint);
    }

    /// <summary>Right-click with a keepsake in hand: read its memory (and, with all of them, the finale).</summary>
    internal static bool TryRead(InventorySlot selected, OnlineGameState online)
    {
        Keepsake keepsake = Find(selected?.itemData?.itemId);
        if (keepsake == null || online == null) return false;
        online.StartCoroutine(Read(keepsake, online));
        return true;
    }

    private static IEnumerator Read(Keepsake keepsake, OnlineGameState online)
    {
        GameAudio.Play("shwip");
        var memory = Pages(new[] { $"— {keepsake.Name} (kỷ vật {NpcNames.Of(keepsake.Npc)} giữ hộ ông) —" }.Concat(keepsake.Memory));
        NpcConversation.ShowPages(string.Empty, memory);
        while (NpcConversation.IsOpen) yield return null;

        var snapshot = online.Snapshot;
        string[] collected = snapshot?.grandpaKeepsakes ?? new string[0];
        string[] required = snapshot?.grandpaKeepsakesRequired ?? new string[0];
        string ending = snapshot?.grandpaEnding;
        if (ending == "good" || ending == "bad")
        {
            NpcConversation.ShowNotice(ending == "good"
                ? "Ngọn đèn dưới căn phòng tròn vẫn cháy sáng. Cả thung lũng đang cùng bạn giữ nó."
                : "Ngoài hiên, \"ông\" vẫn ngồi đó, không chớp mắt.");
            yield break;
        }
        int missing = required.Count(npc => Array.IndexOf(collected, npc) < 0);
        if (required.Length == 0 || missing > 0)
        {
            NpcConversation.ShowNotice($"Bạn đã có {required.Length - missing}/{required.Length} kỷ vật của ông. " +
                "Hãy trở thành người thân của cả làng (8 tim) để nhận đủ.");
            yield break;
        }

        // The Night Without a Moon.
        GameAudio.Play("thunder_small");
        NpcConversation.ShowPages(GrandpaSpeaker, Pages(Finale));
        while (NpcConversation.IsOpen) yield return null;
        NpcConversation.ShowChoices("Bạn sẽ làm gì?", new (string, Action)[]
        {
            ("Thắp sáng kỷ vật — giữ Mạch cùng cả làng", () => Choose(online, "good")),
            ("Phá phong ấn — đưa ông trở về", () => Choose(online, "bad")),
            ("Chưa phải lúc này...", () => NpcConversation.ShowNotice("Ngọn đèn vẫn lụi dần. Khi nào sẵn sàng, hãy đọc lại một kỷ vật.")),
        });
    }

    private static void Choose(OnlineGameState online, string choice)
    {
        online.ChooseGrandpaEnding(choice, (snapshot, error) =>
        {
            if (!string.IsNullOrEmpty(error)) { NpcConversation.ShowNotice(error); return; }
            GameAudio.Play(choice == "good" ? "reward" : "shadowpeep");
            NpcConversation.ShowPages(choice == "good" ? GrandpaSpeaker : string.Empty,
                Pages(choice == "good" ? GoodEnding : BadEnding, choice == "good" ? 1 : 0));
        });
    }
}
