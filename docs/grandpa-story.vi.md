# Bí mật của Người Giữ Mạch — Kịch bản cốt truyện chính

> Tài liệu thiết kế cốt truyện: ông nội, thân phận thật của người chơi, 30 kỷ vật và 2 kết thúc.
> Mã nguồn tương ứng: `Assets/Scripts/Runtime/NPC/GrandpaStory.cs` (lời thoại, ký ức, kết thúc),
> `Backend/GameBackend/GrandpaSecret.cs` (luật trao kỷ vật, lựa chọn cuối), `Assets/Scripts/Runtime/NPC/NpcNames.cs` (tên mới).

---

## 1. Ý tưởng cốt lõi (một câu)

**Ông nội không phải ông ruột của bạn. Ông là "ổ khóa" sống giữ một cơn đói cổ xưa dưới thung lũng, còn bạn là "hạt mầm" do chính mảnh đất sinh ra để thay ông làm ổ khóa. Ông đã giấu bạn đi để bạn được sống một cuộc đời bình thường.**

Câu hỏi cuối game không phải "bạn có đủ mạnh không", mà là: **bạn có học được điều ông không học được, rằng không ai phải gánh một mình?**

## 2. Các game đã tham khảo và điều được mượn

| Game / tác phẩm | Điều học được | Áp dụng vào kịch bản |
|---|---|---|
| **Harvest Moon / Story of Seasons** | Mảnh đất có "thần", nông trại là thánh địa | Mạch Ngàn Mùa là linh hồn sống của thung lũng |
| **Rune Factory** | Nhân vật chính mất ký ức, có nguồn gốc siêu nhiên gắn với đất | Người chơi là "hạt mầm" sinh ra từ gốc cây cổ thụ |
| **Hollow Knight** | "Vật chứa" bị tạo ra để làm phong ấn. Bi kịch của sự hy sinh một mình | Người Giữ Mạch là một cái khóa sống. Ông nội và bà Mạ là những "vật chứa" trước đó |
| **Spiritfarer** | Chủ đề buông bỏ người thân đã mất | Bad end cám dỗ bằng cách "đưa ông trở về". Good end là để ông ra đi thanh thản |
| **Night in the Woods** | Thị trấn nhỏ có bí mật đen tối, cư dân mỗi người biết một mảnh | Mỗi dân làng giữ một mảnh sự thật, ghép lại mới thấy toàn cảnh |
| **Persona / Fire Emblem (Social Link / Support)** | Mối quan hệ tạo ra sức mạnh cốt truyện | Phải đạt 8 tim với từng người mới có kỷ vật. Tình thân chính là phong ấn mới |
| **Undertale** | Lựa chọn đạo đức có hậu quả cơ học thật, không chỉ là đoạn phim | Bad end trừ thẳng 4 tim với cả làng. Good end cộng 2 tim |
| **Pet Sematary (Stephen King) / Fullmetal Alchemist** | Hồi sinh người chết luôn phải trả giá: thứ quay về không còn là họ | "Ông" trong bad end không bao giờ chớp mắt |
| **Ghibli (Mononoke, Totoro)** | Thần rừng hiền nhưng đáng sợ, ranh giới mơ và thực | Trẻ con (Bông, Bin) nhìn thấy hồn ông, người lớn thì không |
| **Ori and the Blind Forest** | Đứa trẻ sinh ra từ Cây Linh Hồn | Hình ảnh đứa bé nằm trong rễ cây, mắt phát sáng xanh |
| **Truyền thuyết Việt Nam (Thổ Công, Sơn Tinh – Thủy Tinh)** | Thần đất giữ nhà, giữ làng. Thiên tai là cái giá của sự mất cân bằng | "Năm Đói", biển rút, cỏ hóa tro. Người giữ đất là một vai trò thiêng |
| **Kentucky Route Zero / What Remains of Edith Finch** | Kể chuyện qua đồ vật và ký ức rời rạc | Mỗi kỷ vật là một "ký ức" đọc riêng, có thể nhặt theo bất kỳ thứ tự nào |

**Nguyên tắc rút ra:**
1. Bí ẩn được kể qua **đồ vật**, không qua những đoạn độc thoại dài.
2. Mỗi mảnh ký ức phải **đứng được một mình**, vì người chơi nhận kỷ vật theo thứ tự tùy ý.
3. Lựa chọn cuối phải **cám dỗ thật sự**. Bad end không được trông "rõ là ác" mà phải là thứ người chơi muốn: gặp lại ông.
4. Gameplay và cốt truyện là một: **tình bạn 8 tim chính là phong ấn**, không phải phần thưởng phụ.

## 3. Thế giới và thuật ngữ

- **Mạch Ngàn Mùa** (gọi tắt "Mạch"): trái tim sống dưới thung lũng. Mọi mùa màng đều từ nó mà ra. Nó "đập" một nhịp mỗi rạng đông.
- **Kẻ Ăn Mùa**: cơn đói không đáy nằm bên dưới Mạch. Không phải quỷ mà là "sự trống rỗng", có thể bắt chước giọng của người đã mất.
- **Người Giữ Mạch**: người tự nguyện làm "ổ khóa", dùng tuổi thọ của mình để giữ Kẻ Ăn Mùa ngủ yên. Người giữ trước ông nội là **bà Mạ**.
- **Đêm Không Trăng**: đêm Mạch đập mạnh nhất. Phong ấn yếu nhất, và cũng là lúc nó sinh ra "hạt mầm" kế vị.
- **Căn phòng tròn**: hầm bí mật dưới sàn nhà trang trại, có 8 cột gỗ và một ngọn đèn ở giữa.

## 4. Nhân vật

### Ông nội: Kiên ("Người Gieo Hạt")
- 52 năm trước là kỹ sư khảo sát trẻ của một công ty khai khoáng. Vì tò mò và kiêu ngạo, ông cho khoan vào đồi tây, làm nứt phong ấn và đánh thức Kẻ Ăn Mùa.
- Bà Mạ chết để vá phong ấn. Ông mang mặc cảm tội lỗi, mua mảnh đất với giá một đồng xu và thay bà làm Người Giữ Mạch.
- Ông âm thầm cứu làng trong Năm Đói (trả nợ, phát hạt giống, gánh nước, cứu bé Mây) dưới bí danh "Người Gieo Hạt".
- Sai lầm của ông: tin rằng phải **gánh một mình**. Ông hiểu sai lời tiên tri của sa mạc.
- Ông đã chết, nhưng hồn vẫn ở lại làm ổ khóa. Ông xuất hiện với trẻ con và người say (Bông, Bin, Sơn).

### Người chơi: "Hạt mầm"
- 25 năm trước, vào Đêm Không Trăng, gốc cây cổ thụ trên đồi tây tách đôi, bên trong có một đứa bé đang khóc. Đó là người kế vị do Mạch sinh ra.
- Ông nuôi đứa bé vài tuần (đi đến đâu cỏ mọc đến đó). Khi Kẻ Ăn Mùa bắt đầu "gõ cửa", ông bế đứa bé lên chuyến xe đêm, gửi vào thành phố, làm giấy tờ cho một cuộc đời bình thường và nói dối rằng đó là cháu ruột.
- Lá thư để lại nông trại là lời gọi cuối cùng: nhịp đập của Mạch sẽ dừng đúng năm bạn 25 tuổi.

### Dân làng (tên mới)
ID nội bộ trong code/dữ liệu giữ nguyên để không làm hỏng save và lịch trình. Chỉ tên hiển thị thay đổi.

| ID cũ | Tên mới | Vai trò | Thích nhất (Love) | Ghét (Hate) |
|---|---|---|---|---|
| George | Ông Hòa | Cựu đốc công mỏ, chứng nhân đêm khoan | Rễ mùa đông, Khoai tuyết, Cà phê, Bữa trưa nhà nông | Bánh sô-cô-la, Chất nhờn |
| Evelyn | Bà Cúc | Người băng bó cho ông | Tulip, Nghệ tây, Bánh quy, Pancake | Joja Cola, Chất nhờn, Đất sét |
| Clint | Thạch | Thợ rèn, giữ mũi khoan | Thỏi iridium, Thỏi sắt, Món của thợ mỏ, Bia | Bánh hồng, Dừa |
| Demetrius | Viễn | Nhà khoa học | Bọ ba thùy, Hóa thạch ốc anh vũ, Pin, Quả cổ đại | Bánh kỳ lạ, Dưa muối |
| Lewis | Định | Trưởng làng, giữ khế ước | Thu hoạch mùa thu, Súp chowder, Rượu vang, Phô mai dê | Chất nhờn, Bánh kỳ lạ |
| Linus | Mộc | Người sống trong rừng | Dâu đen, Mận dại, Nấm morel, Hạt phỉ | Bánh hồng, Bánh sô-cô-la |
| Marnie | Nga | Chủ trại chăn nuôi | Sữa lớn, Sữa dê lớn, Trứng lớn, Bánh đại hoàng | Chất nhờn, Bánh kỳ lạ |
| Willy | Hải | Ngư phủ | Cá tầm, Cá ngừ, Lẩu cá | Joja Cola, Chất nhờn |
| Gus | Phúc | Chủ quán ăn | Dầu nấm truffle, Nấm truffle, Phô mai, Tỏi | Bánh kỳ lạ, Chất nhờn |
| Pierre | Lộc | Chủ tiệm tạp hóa | Thỏi vàng, Quả cổ đại, Dâu ngọc ngọt, Khế | Joja Cola (đồ của đối thủ), Chất nhờn |
| Jodi | Lan | Mẹ hai con, em của bé Mây | Pancake, Súp củ cải, Trứng tráng, Súp lơ | Chất nhờn, Joja Cola |
| Kent | Hùng | Cựu quân nhân | Đậu hầm, Khoai chiên, Bữa trưa nhà nông | Bánh kỳ lạ, Chất nhờn |
| Robin | Đào | Thợ mộc | Gỗ cứng, Nhựa sồi, Nhựa thông | Chất nhờn, Bánh kỳ lạ |
| Leah | Thảo | Họa sĩ | Dương xỉ non, Mận dại, Nhựa sồi, Siro phong | Dưa muối, Chất nhờn |
| Elliott | Tùng | Nhà thơ | Rượu mật ong, San hô, Bánh phong, Nhím biển | Joja Cola, Chất nhờn |
| Harvey | Minh | Bác sĩ | Trà xanh, Siêu bữa ăn, Salad | Joja Cola, Bánh kỳ lạ |
| Emily | Ngân | Thợ may, tâm linh | Lông vịt, Hoa lấp lánh, Hoa nhạc xanh, Chè gạo | Lươn chiên, Lươn |
| Caroline | Hạnh | Mê trà và nhà kính | Trà xanh, Hồng tiên, Mật ong, Bánh việt quất | Ớt cay, Lươn |
| Pam | Loan | Tài xế xe buýt, đã cai rượu | Nước ép, Trà xanh, Bữa trưa nhà nông, Dưa lưới | Joja Cola, Chất nhờn (ghét cả bia rượu) |
| Sandy | Cát | Chủ tiệm sa mạc | Quả xương rồng, Cá cát, Dừa, Hoa lấp lánh | Chất nhờn, Joja Cola |
| Penny | Hiền | Cô giáo | Hoa nhạc xanh, Bánh việt quất, Việt quất, Đào | Chất nhờn, Lươn |
| Maru | Trâm | Kỹ sư, thiên văn | Pin, Thỏi iridium, Thạch anh tinh luyện, Giọt lệ băng | Bánh kỳ lạ, Đất sét |
| Haley | Vy | Nhiếp ảnh | Hồng tiên, Dâu tây, Bánh hồng | Chất nhờn, Lươn, Hải sâm |
| Alex | Khang | Vận động viên | Burger sinh tồn, Siêu bữa ăn, Cá dorado, Sữa dê | Dưa muối, Chất nhờn |
| Abigail | Linh | Thích phiêu lưu, huyền bí | Kim cương, Thạch anh lửa, Tinh chất mặt trời, Bánh sô-cô-la | Đất sét, Joja Cola |
| Sebastian | Đăng | Lập trình viên, sống về đêm | Tinh chất hư không, Cơm cuộn maki, Cá ma, Trứng hư không | Salad, Bồ công anh |
| Sam | Tú | Nhạc công | Cà phê, Burger sinh tồn, Taco cá, Kem | Đất sét, Dưa muối |
| Shane | Sơn | Đang cai rượu | Trứng chiên, Nấm chiên, Khoai chiên | Đất sét, Bồ công anh (không thích cả bia) |
| Vincent | Bin | Cậu bé | Dâu tây, Kem, Sò | Ớt cay, Chất nhờn |
| Jas | Bông | Cô bé | Bánh quy, Kem, Bồ công anh, Dâu đen | Ớt cay, Chất nhờn, Đất sét |

Danh sách đầy đủ (gồm cả Like và Dislike) nằm trong `Assets/Content/Data/NPCGiftTastes.json`. Lời thoại khi nhận quà đã được viết lại bằng tiếng Việt cho hợp tính cách mới.

## 5. Cơ chế

1. **Nhận kỷ vật:** khi điểm thân thiết với một dân làng ≥ **2000 (8 tim)**, lần nói chuyện tiếp theo người đó sẽ trao "Kỷ vật của ông" kèm một lời dặn. Lời dặn chung của ông: *"Khi nào nó thật sự là người của làng, hãy đưa nó cái này."*
2. **Ngoại lệ vợ/chồng:** người bạn đời không giữ kỷ vật, vì ông không thể biết trước người đó là ai, và họ đã là gia đình. Server có sẵn trường `PlayerProgress.Spouse`. Khi làm hệ thống kết hôn chỉ cần gán trường này, số kỷ vật cần thu thập tự giảm còn 29.
3. **Túi đầy:** NPC sẽ nhắn dọn túi rồi quay lại. Kỷ vật chưa bị mất.
4. **Đọc ký ức:** cầm kỷ vật trên tay và nhấn chuột phải để đọc ký ức. Kỷ vật không bán, không giao hàng và không tặng lại được.
5. **Đêm Không Trăng:** khi đã có đủ kỷ vật, lần đọc tiếp theo sẽ mở màn kết, gồm 3 lựa chọn:
   - **Thắp sáng kỷ vật, giữ Mạch cùng cả làng** → GOOD END
   - **Phá phong ấn, đưa ông trở về** → BAD END
   - **Chưa phải lúc này** (hoãn lại, đọc kỷ vật lần nữa để quay lại)
6. Lựa chọn là **vĩnh viễn** (server lưu `GrandpaEnding`).

## 6. Cấu trúc 5 hồi (30 ký ức)

Người chơi nhặt theo thứ tự bất kỳ, nhưng mỗi mảnh thuộc về một hồi. Khi ghép lại thành một mạch truyện hoàn chỉnh:

### Hồi 1: Người khảo sát đánh thức đất
| Người giữ | Kỷ vật | Mảnh sự thật |
|---|---|---|
| Ông Hòa | Mũ thợ mỏ móp méo | Đêm khoan: mũi khoan rút lên quấn rễ cây chảy nhựa xanh, cả thung lũng nghe tiếng hát dưới đất |
| Bà Cúc | Khăn tay thêu hoa cúc | Tay ông bỏng hình rễ cây. Ông mê sảng *"Nó đói"*. Mắt ông đổi sang màu xanh lá |
| Thạch | Mũi khoan hóa đá | Thép bị vân đá mọc xuyên qua, vẫn ấm, có nhịp đập |
| Viễn | Sổ đo địa chấn | Thung lũng đập một nhịp mỗi rạng đông, yếu dần. Nhịp sẽ dừng vào năm "đứa trẻ" 25 tuổi |
| Định | Tờ khế ước bị xé đôi | Mua đất giá 1 đồng từ gia đình bà Mạ. Không được rời đi quá 7 ngày, không được đào sâu |
| Mộc | Sáo xương | Ông thổi sáo "ru Mạch" để thứ bên dưới ngủ tiếp |

### Hồi 2: Năm Đói
| Người giữ | Kỷ vật | Mảnh sự thật |
|---|---|---|
| Nga | Chuông đồng của đàn bò | Cỏ hóa tro, đàn bò chết. Ông gánh nước tưới cả năm trời |
| Hải | Mỏ neo nhỏ | Biển rút 300 thước. Ông chèo ra thả một vật phát sáng xuống biển: *"Tôi trả lại"* |
| Phúc | Sổ ghi nợ của quán | Mọi khoản nợ được trả bằng vàng dính đất, ký "Người Gieo Hạt" |
| Lộc | Hạt giống không tên | Bao hạt cứu cả làng. Còn một hạt "đang đợi chủ" và nó ấm lên khi bạn cầm |
| Lan | Kẹp tóc trắng | Bé Mây mất tích 3 ngày, tóc bạc trắng: *"Ông Kiên bảo nó ăn ông thay con"* |
| Hùng | Huy hiệu bạc | Ông một mình chặn đoàn xe công ty có súng. Mắt ông sáng xanh như đom đóm |

### Hồi 3: Người Giữ Mạch
| Người giữ | Kỷ vật | Mảnh sự thật |
|---|---|---|
| Đào | Bản vẽ ngôi nhà | Căn phòng tròn dưới sàn, 8 cột gỗ: *"Một người không đủ. Nhưng tôi chỉ có một mình."* |
| Thảo | Bức ký họa than chì | Bà Mạ thân bằng rễ cây cầm đèn. Ông cũng thế. *"Đừng để đứa trẻ thành bức vẽ thứ ba"* |
| Tùng | Bản thảo dang dở | Ông trả tuổi thọ cho đất (60 tuổi trông như 90). *"Cháu ơi, đừng trả bằng cách của ông"* |
| Minh | Bệnh án viết tay | Mạch của ông trùng nhịp địa chấn: *"Tôi là cái khóa"*. Ai đó viết thêm: *"Ổ khóa nào cũng cần một chiếc chìa"* |
| Ngân | Mảnh vải dệt chỉ xanh | Giấc mơ: ông lão khâu rễ vào đất, nhờ dệt vải cho "đứa trẻ có đôi mắt màu lá" |
| Hạnh | Ấm trà sứt mẻ | Ông thú nhận: điều ông sợ nhất là thứ dưới kia sẽ đòi người tiếp theo |
| Loan | Vé xe buýt cuối cùng | Chuyến xe đêm 25 năm trước: ông ôm cái bọc phát sáng, hát ru, rồi về một mình và khóc |
| Cát | Hũ cát phát sáng | Lời tiên tri: *"Một trái tim không thể giữ cả mạch đất. Nhưng một ngôi làng thì có thể."* Ông đã hiểu sai |

### Hồi 4: Đứa trẻ trong rễ cây (thân phận thật)
| Người giữ | Kỷ vật | Mảnh sự thật |
|---|---|---|
| Hiền | Sổ điểm danh cũ | Một đứa trẻ học 3 ngày, nơi sinh: "Gốc cây, đồi tây", rồi bị tẩy tên |
| Trâm | Bản đồ sao | Đêm không trăng, sao chổi xanh, gốc cây tách đôi, trùng ngày sinh của bạn |
| Vy | Tấm ảnh mờ | Ông bế đứa bé quấn trong rễ cây, mắt sáng xanh. *"Tôi sẽ không trao đứa bé cho nó."* |
| Khang | Quả bóng da sờn | Đứa bé đi đâu cỏ mọc đó. Đất dưới nhà rung như có ai gõ cửa từ bên dưới |
| Linh | Búp bê rơm | Búp bê khắc tên bạn: *"Để cháu biết cháu từng được yêu, trước cả khi biết mình là ai"* |
| Đăng | Băng cassette cũ | **Lời thú nhận:** *"Cháu không mang dòng máu của ông. Cháu là hạt mầm của Mạch Đất..."* |
| Tú | Bản nhạc ru | *"Đất không đòi được đứa trẻ có người thương"*. Đây là chìa khóa của good end |

### Hồi 5: Lời nhắn cuối
| Người giữ | Kỷ vật | Mảnh sự thật |
|---|---|---|
| Sơn | Đèn bão cũ | Hồn ông bên giếng: *"Nó về chưa? ... Bảo nó: ông vẫn đang giữ cửa."* |
| Bin | Viên bi xanh | Mỗi viên bi là một giọt Mạch. Gom đủ của cả làng thì thấy được cánh cửa |
| Bông | Vòng hoa cúc dại | **Lời nhắn quan trọng nhất:** *"Đừng làm như ta. Đừng gánh một mình."* |

## 7. Đêm Không Trăng (màn kết)

1. Tất cả kỷ vật phát sáng. Mặt đất đập một nhịp rồi tắt.
2. Bạn xuống căn phòng tròn. Ông nội trong suốt như sương, rễ quấn tới ngực: *"Cháu về rồi."*
3. Ông kể toàn bộ sự thật: Mạch, Kẻ Ăn Mùa, phong ấn sắp vỡ.
4. **Kẻ Ăn Mùa** lên tiếng bằng chính giọng ông, lạnh và rỗng: *"Phá phong ấn đi. Ta sẽ trả ông ngươi lại, bằng xương bằng thịt."*
5. Ông nội: *"Đừng nghe nó. Nhưng cũng đừng làm như ông."*
6. Người chơi chọn.

**Thiết kế cám dỗ:** lựa chọn xấu được trình bày như một hành động *yêu thương*: muốn gặp lại người thân. Đó là điều khiến nó đau đớn (học từ Spiritfarer và Pet Sematary).

## 8. Hai kết thúc

### GOOD END: "Mùa Ngàn Hoa"
- Bạn đặt các kỷ vật quanh 8 cột gỗ. Mỗi kỷ vật thắp một ngọn lửa xanh.
- Cả làng cùng mơ một giấc mơ chung: mỗi người cầm một ngọn đèn, đứng thành vòng tròn quanh trang trại.
- Phong ấn từ một ổ khóa trở thành **một vòng tay**. Kẻ Ăn Mùa ngủ yên vì "cả làng đã cùng nhau no đủ".
- Rễ buông khỏi ông. Ông tan thành hạt giống sáng: *"Ông tự hào về cháu. Mùa này là của cháu."*
- Thung lũng nở hoa trái mùa. Bạn là Người Giữ Mạch mới nhưng **không bao giờ phải giữ một mình**.
- **Phần thưởng:** +500 điểm thân thiết (2 tim) với toàn bộ dân làng.

### BAD END: "Mùa Câm"
- Bạn đập vỡ ngọn đèn. Tiếng thủy tinh vỡ như một tiếng cười.
- Ông trở về, má hồng hào, mỉm cười... nhưng **không bao giờ chớp mắt**.
- Vàng mọc lên khỏi đất như cỏ dại. Sắc màu thung lũng nhạt dần. Dân làng nhìn bạn như người lạ (ký ức về bạn "bị ăn mất").
- Mỗi tối "ông" ngồi ngoài hiên: *"Mùa sau... ngon không cháu?"*
- **Hậu quả:** +20.000g, nhưng −1000 điểm thân thiết (−4 tim) với toàn bộ dân làng.

## 9. Gợi ý mở rộng (chưa làm)
- Cắt cảnh có hình ảnh riêng cho Đêm Không Trăng (căn phòng tròn, 8 cột gỗ, ngọn đèn), xem danh sách hình ảnh trong `docs/remake-2d-asset-list.vi.md`.
- Sau good end: căn phòng tròn trở thành nơi ghé thăm được, ngọn đèn cho buff may mắn mỗi ngày.
- Sau bad end: thêm NPC "Ông" ngồi trước hiên nhà mỗi tối, hội thoại lặp lại đầy rợn người.
- Hệ thống kết hôn: chỉ cần gán `PlayerProgress.Spouse`. Thêm một đoạn trong màn kết nơi người bạn đời đứng cạnh bạn trong vòng tròn.
- Thư từ ông nội gửi vào hòm thư sau mỗi 5 kỷ vật, để người chơi biết mình đang tiến gần tới màn kết.
