using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The library's lost books: each found book (object 102, sent to the library at once) fills the
/// next of 21 shelf places (ArchaeologyHouse Buildings "Action Notes 0".."Notes 20"). Reading a
/// shelf opens its book; a shelf whose book is still lost says so. The books are this game's own:
/// notes left by the valley's old librarian about farming, the mines, the museum and the town. The first one was
/// never lost; note N needs N books found, and those not read yet have an open book over their shelf.
/// </summary>
internal static class LibraryBooks
{
    private const string MapName = "ArchaeologyHouse";

    // "Action Notes N": the shelf tile of book N.
    private static readonly Vector2Int[] Shelves =
    {
        new(9, 13), new(9, 12), new(9, 11), new(9, 10), new(9, 4), new(10, 4), new(11, 4), new(12, 4), new(13, 4),
        new(15, 4), new(16, 4), new(17, 4), new(19, 4), new(20, 4), new(21, 4), new(11, 8), new(12, 8), new(13, 8),
        new(9, 9), new(9, 8), new(9, 7)
    };

    private static readonly (string Title, string[] Pages)[] Books =
    {
        ("Gieo hạt cho đúng mùa", new[]
        {
            "Mỗi loại hạt chỉ hợp một mùa. Củ cải, khoai tây, đậu và súp lơ là cây mùa xuân; dưa, ớt, hoa bia sống vào mùa hạ; dền và bí ngô thì chờ mùa thu.",
            "Đêm chuyển mùa, cây trái mùa sẽ héo khô. Hãy tính số ngày còn lại của mùa trước khi gieo, đừng để công sức cả tháng hóa thành rơm."
        }),
        ("Đất cũng cần nghỉ", new[]
        {
            "Sang mùa mới, những luống đất bỏ trống sẽ trở lại thành đất thường, phân bón cũng trôi đi theo.",
            "Người nông dân khéo tay thường dọn cây héo ngay sáng đầu mùa rồi cuốc lại một lượt. Đất mới cuốc giữ nước tốt hơn bạn nghĩ."
        }),
        ("Nước là cơn mưa của người nghèo", new[]
        {
            "Cây chỉ lớn sau một ngày được tưới. Ngày mưa thì trời tưới hộ, đừng phí sức xách nước.",
            "Thợ rèn trong thị trấn có thể nâng cấp bình tưới. Một bình tưới tốt tưới được cả dãy luống chỉ với một lần vẩy."
        }),
        ("Phân bón và những bí mật dưới lớp đất", new[]
        {
            "Phân bón rải trước khi gieo giúp nông sản đẹp hơn, bán được giá hơn. Có loại giữ ẩm, có loại giúp cây lớn nhanh.",
            "Đừng quên: phân bón chỉ ở lại với đất cho đến hết mùa."
        }),
        ("Nghề câu và những chiếc rương dưới nước", new[]
        {
            "Mỗi con cá có tính khí riêng. Giữ thanh câu theo sát con cá, kiên nhẫn là tất cả.",
            "Thỉnh thoảng một chiếc rương nhỏ trồi lên giữa lúc kéo cá. Bên trong có thể là quặng, đá quý, đôi khi là cả một cuốn sách như cuốn bạn đang đọc."
        }),
        ("Xuống hầm mỏ", new[]
        {
            "Mỗi tầng mỏ có một chiếc thang ẩn dưới những tảng đá. Đập đá nhiều thì thang sẽ lộ ra.",
            "Cứ năm tầng lại có một trạm thang máy. Các tầng chẵn mười là nơi người xưa cất rương, và quái vật cũng tránh xa những tầng ấy."
        }),
        ("Quái vật trong lòng đất", new[]
        {
            "Dơi lao thẳng vào người, chất nhờn thì nhảy chậm mà dai. Bị đánh trúng, bạn sẽ bị hất lùi một quãng, hãy giữ khoảng cách.",
            "Ăn trước khi xuống sâu. Ngất trong mỏ thì sẽ có người đưa bạn lên, nhưng túi đồ và ví tiền sẽ nhẹ đi đáng kể."
        }),
        ("Chạc ná của người kiên nhẫn", new[]
        {
            "Chạc ná không cần lại gần quái vật. Giữ để kéo căng, buông tay để bắn; kéo càng căng, viên đạn bay càng xa.",
            "Gỗ, đá, quặng hay than đều làm đạn được. Quặng quý thì đau hơn, nhưng cũng tiếc hơn."
        }),
        ("Bên trong một khối geode", new[]
        {
            "Những khối đá tròn nhặt được trong mỏ gọi là geode. Mang chúng tới thợ rèn, ông ấy sẽ bổ ra giúp bạn.",
            "Bên trong có thể là khoáng vật lấp lánh mà bảo tàng còn thiếu. Đừng vội bán khi chưa xem bảo tàng đã có hay chưa."
        }),
        ("Gửi lời tới bảo tàng", new[]
        {
            "Gunther trông coi bảo tàng này. Mỗi cổ vật, mỗi khoáng vật bạn mang tới sẽ được bày trang trọng lên bàn.",
            "Cứ thêm vài món, Gunther lại có quà cảm ơn. Người ta đồn ai góp đủ chín mươi lăm món sẽ nhận được một quả kỳ lạ làm sức bền tăng mãi mãi."
        }),
        ("Những vị khách nhỏ trong Nhà văn hóa", new[]
        {
            "Trong Nhà văn hóa cũ có những sinh vật nhỏ bé tên là Junimo. Chúng thích những món quà từ ruộng đồng, sông suối và hầm mỏ.",
            "Hoàn thành một gian phòng, đêm hôm ấy các Junimo sẽ lặng lẽ sửa một thứ gì đó trong thung lũng: nhà kính, cây cầu, chiếc xe buýt..."
        }),
        ("Đường tắt bằng xe goòng", new[]
        {
            "Ngày xưa thung lũng có một mạng xe goòng nối trạm xe buýt, thị trấn, hầm mỏ và mỏ đá.",
            "Xe đã hỏng từ lâu. Ai sửa được Phòng Lò Hơi trong Nhà văn hóa thì có lẽ sẽ được đi lại nhẹ chân hơn nhiều."
        }),
        ("Bảng xếp hạng mùa", new[]
        {
            "Bốn mùa có bốn bảng riêng. Doanh thu chỉ tính nông sản và sản phẩm vật nuôi do chính nông trại của bạn làm ra và bán được trong mùa; đồ mua về, được tặng hay chế biến thì không tính.",
            "Hết ngày 28, doanh thu được ghi lại rồi tính lại từ 0; tiền và tài sản của bạn giữ nguyên. Đạt mốc Đồng, Bạc, Vàng hay Kim Cương thì nhận thưởng ngay: tiền, hạt giống hiếm, và với Kim Cương là khung tên cùng danh hiệu.",
            "Lúc 0, 8 và 16 giờ (giờ Việt Nam), những ai vừa xong cùng một mùa được xếp hạng với nhau. Năm đầu ở giải Tân Binh, năm hai Chủ Trại, từ năm ba là Đại Điền Chủ. Ba hạng đầu được giảm tiền thuê nông trại chính một lần; nếu chưa đủ năm nông trại thì chỉ hạng nhất có thưởng."
        }),
        ("Tiền thuê đất", new[]
        {
            "Nông trại đầu tiên của bạn là đất thuê. Mỗi tuần, tiền thuê sẽ tự trừ vào buổi sáng.",
            "Thiếu tiền thì khoản nợ treo lại, và trong lúc nợ bạn chưa thể mở thêm luống mới ở nông trại. Những khu đất bạn mở khóa hay thắng đấu giá thì không tốn tiền thuê. Cứ để dành một chút trước ngày đóng tiền."
        }),
        ("Phiên đấu giá đất", new[]
        {
            "Trên tivi còn có phiên đấu giá những mảnh đất tốt. Người trả giá cao nhất khi phiên kết thúc sẽ giữ mảnh đất ấy mãi mãi.",
            "Mỗi người giữ được nhiều nhất mười khu đất, tính cả nông trại đầu tiên. Hãy cân nhắc giữa tiền mặt hôm nay và vụ mùa ngày mai."
        }),
        ("Lòng người trong thị trấn", new[]
        {
            "Mỗi người trong thị trấn có món mình thích và món mình ghét. Một món quà đúng ý đáng giá hơn cả rổ quà vô tình.",
            "Mỗi tuần, mỗi người chỉ nhận vài món. Nhưng vào ngày sinh nhật, ai cũng sẵn lòng nhận thêm một món quà."
        }),
        ("Sức lực của người làm vườn", new[]
        {
            "Cuốc, bổ, tưới, đào, mọi việc đều tốn sức. Khi kiệt sức, mọi thứ chậm lại, và quá nửa đêm bạn sẽ ngất ngay tại chỗ.",
            "Đồ ăn hồi sức, đồ uống cũng vậy. Hãy rê chuột lên món ăn trong túi để biết nó hồi bao nhiêu năng lượng và máu."
        }),
        ("Bầu trời thung lũng", new[]
        {
            "Dự báo thời tiết trên tivi hiếm khi sai. Ngày mưa là ngày nghỉ của bình tưới, ngày bão thì nên tránh xa những cây cao.",
            "Mùa đông lạnh giá nhưng không phải vô ích: mỏ và sông vẫn chờ người siêng năng."
        }),
        ("Thung lũng không chỉ có một người", new[]
        {
            "Bạn không làm nông một mình. Những người nông dân khác cũng đi lại trong thị trấn, trên đầu họ là tên của họ.",
            "Cầm một món đồ và bấm vào họ để tặng quà. Người đứng đầu bảng xếp hạng thì đội vương miện, ai nhìn cũng biết."
        }),
        ("Thư của người ông", new[]
        {
            "Nông trại này từng là của một người ông. Ông để lại lời dặn cho đứa cháu sẽ quay về một ngày nào đó.",
            "Người trong thị trấn vẫn giữ những kỷ vật của ông. Thân thiết với họ đủ lâu, họ sẽ trao lại cho bạn."
        }),
        ("Lời cuối của người giữ thư viện", new[]
        {
            "Nếu bạn đọc tới cuốn này, nghĩa là bạn đã tìm lại đủ hai mươi mốt cuốn sách thất lạc. Cảm ơn bạn.",
            "Thư viện này chưa bao giờ trọn vẹn đến thế. Hãy để những trang sách ở lại đây cho người đến sau."
        })
    };

    private static OnlineGameState Online => LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>();

    /// <summary>LibraryMuseum.resetLocalState: the shelves with a note to read.</summary>
    internal static IEnumerable<Vector2Int> Unread(OnlineGameSnapshot snapshot)
    {
        for (int note = 0; note < Shelves.Length && note <= snapshot.lostBooksFound; note++)
            if (snapshot.milestones?.HasSeen("lb_" + note) != true) yield return Shelves[note];
    }

    /// <summary>The action button on a shelf: its book, or a note that it is still lost.</summary>
    internal static bool TryRead(Vector2? pointer, Vector3 standing, Vector2 facing)
    {
        var location = LocationManager.Instance?.CurrentLocation;
        if (location == null || location.ContentMapName != MapName) return false;
        Vector2 target = pointer ?? (Vector2)standing + (facing.sqrMagnitude > 0.001f ? facing.normalized : Vector2.up);
        for (int book = 0; book < Shelves.Length; book++)
        {
            Vector2 shelf = location.TileCenter(Shelves[book].x, Shelves[book].y);
            if ((target - shelf).sqrMagnitude > 0.6f * 0.6f || ((Vector2)standing - shelf).sqrMagnitude > 2.2f * 2.2f) continue;
            Read(book);
            return true;
        }
        return false;
    }

    /// <summary>GameLocation.readNote: a letter, or that the book is still missing.</summary>
    private static void Read(int book)
    {
        var online = Online;
        if (online?.Snapshot == null) return;
        if (book > online.Snapshot.lostBooksFound)
        {
            NpcConversation.ShowNotice("Chỗ này trên giá còn trống. Cuốn sách vẫn chưa được tìm thấy.");
            return;
        }
        var (title, pages) = Books[book];
        NpcConversation.ShowLetter(title + "^^" + string.Join("^^", pages), false, null);
        if (online.Snapshot.milestones?.HasSeen("lb_" + book) != true) MuseumDisplay.Tell(online, "lb_" + book);
    }
}
