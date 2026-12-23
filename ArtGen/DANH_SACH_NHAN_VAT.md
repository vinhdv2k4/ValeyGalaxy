# Danh sách nhân vật cần vẽ

Lấy từ nhánh `feature/title-art-3-buttons`, chỉ gồm những sheet game đang dùng.
Số frame là số ô có hình trong sheet hiện tại (đếm bằng `scripts/count_character_frames.py`).
Mỗi nhân vật giữ nguyên kích thước ảnh, vị trí ô và số frame; thiết kế nhân vật là của riêng mình.

## 1. Gia súc, gia cầm (27 sheet)

Hàng trong sheet: đi xuống, đi phải, đi lên. Đi trái là hình đi phải lật lại.

| Con | Ô | Frame | Animation | Sheet |
|---|---|---|---|---|
| Gà | 16x16 | 28 | đi 4 frame mỗi hướng, ngủ, mổ thức ăn 4 frame | trắng, nâu, xanh, đen, vàng + gà con mỗi màu |
| Vịt | 16x16 | 56 | như gà | 1 |
| Thỏ | 16x16 | 28 | như gà | lớn, con |
| Khủng long nhỏ | 16x16 | 28 | như gà | 1 |
| Bò | 32x32 | 20 | đi 4 frame mỗi hướng, ngủ, ăn cỏ 4 frame | trắng, nâu + bê mỗi màu |
| Dê | 32x32 | 20 | như bò | lớn, con |
| Cừu | 32x32 | 20 | như bò | có lông, đã cạo, con |
| Heo | 32x32 | 20 | như bò + ủi đất tìm nấm | lớn, con |
| Đà điểu | 32x32 | 20 | như bò | lớn, con |

Gà con trắng và gà con vàng có 56 ô, các gà khác 28 ô.

## 2. Thú cưng và ngựa (7 sheet)

| Con | Ô | Frame | Animation |
|---|---|---|---|
| Mèo (3 màu) | 32x32 | 32 | đi 4 hướng, ngồi, liếm lông, nằm, lăn ra, vồ, ngủ |
| Chó (3 màu) | 32x32 | 34 | đi 4 hướng, ngồi, vẫy đuôi, thở, chạy nhanh, ngủ |
| Ngựa | 32x32 | 28 | đứng 3 hướng, đi 6 frame mỗi hướng, đứng ngang cử động 5 frame, đầu ngựa che người cưỡi |

## 3. Dân làng (31 người, ô 16x32)

Ai cũng có đi bộ 4 hướng x 4 frame = 16 frame. "Riêng" là số frame hành động khác.
"Mặt" là số ảnh chân dung 64x64 lúc nói chuyện.

| Ô của | Frame | Riêng | Mặt | Hành động riêng game gọi tới |
|---|---|---|---|---|
| Abigail | 54 | 38 | 10 | chơi game, ngồi, thổi sáo, ngủ |
| Alex | 51 | 35 | 12 | ném bóng, nâng tạ, ngồi, ngủ |
| Caroline | 28 | 12 | 4 | tập thể dục, đọc sách, ngủ |
| Clint | 42 | 26 | 8 | rèn búa, ngủ |
| Demetrius | 32 | 16 | 8 | nhảy, đọc, ghi chép, đồ bảo hộ, ngủ |
| Elliott | 51 | 35 | 9 | đọc, ngồi, uống, ngủ |
| Emily | 56 | 40 | 8 | tập thể dục, ngủ |
| Evelyn | 24 | 8 | 4 | ngồi, làm vườn |
| George | 24 | 8 | 4 | ngủ |
| Gus | 27 | 11 | 4 | lau ly, ngồi, ngủ |
| Haley | 50 | 34 | 14 | chụp ảnh, ngủ |
| Harvey | 56 | 40 | 12 | nghe đài, ăn, đọc, khám bệnh, ngủ |
| Jas | 28 | 12 | 6 | đọc, nhảy dây, ngủ |
| Jodi | 28 | 12 | 6 | rửa chén, tập thể dục, ngồi, ngủ |
| Kent | 20 | 4 | 6 | ngủ |
| Leah | 50 | 34 | 9 | tạc tượng, vẽ, ngủ |
| Lewis | 32 | 16 | 6 | làm vườn, uống, ngủ |
| Linus | 27 | 11 | 6 | ngủ |
| Marnie | 36 | 20 | 6 | tập thể dục, uống, ngủ |
| Maru | 45 | 29 | 10 | ngồi, sửa máy, ngủ (+ đồ y tá: 20 frame, 6 mặt) |
| Pam | 40 | 24 | 6 | ngồi, ngủ |
| Penny | 52 | 36 | 13 | rửa chén, đọc, ngồi, vẫy tay, ngủ |
| Pierre | 28 | 12 | 6 | ngủ |
| Robin | 40 | 24 | 8 | nhảy, tập thể dục, ngủ |
| Sam | 56 | 40 | 12 | đàn, chơi máy, trượt ván, bi-a, làm việc, ngủ (+ đồ siêu thị: 56 frame, 12 mặt) |
| Sandy | 20 | 4 | 4 | vẫy tay |
| Sebastian | 60 | 44 | 10 | máy tính, đánh bài, hút thuốc, ngủ |
| Shane | 52 | 36 | 12 | uống, làm việc, ngủ (+ đồ siêu thị: 28 frame, 12 mặt) |
| Vincent | 28 | 12 | 4 | đọc, chơi, ngủ |
| Willy | 41 | 25 | 4 | câu cá |
| Wizard | 23 | 7 | 2 | |

Đứng quầy / canh cửa: Marlon (13 frame), Gunther (7), Bouncer (1); mỗi người 1 mặt.

## 4. Quái (27 sheet, 20 dáng)

Đã vẽ đủ 27 sheet + cụm lửa (Fireball), chờ duyệt. Ảnh ở `sheets/monsters`, script ở `scripts/monsters`.

| Quái | Ô | Frame | Animation | Sheet cùng dáng |
|---|---|---|---|---|
| Dơi | 16x24 | 16 | bay 4 frame, treo ngủ | thường, băng, lửa, tím |
| Đầu lâu bay | 16x16 | 9 | bay | 1 |
| Bọ | 16x16 | 17 | bò 4 hướng | thường, giáp |
| Bụi than | 16x24 | 4 | nhảy 4 frame | 1 |
| Ruồi | 16x24 | 17 | bay | 1 |
| Ma | 16x24 | 20 | trôi | thường, đen |
| Slime | 16x24 | 42 | nhún, nhảy; code tô màu xanh/đỏ/tím | 1 |
| Slime lớn | 32x32 | 8 | nhún; code tô màu | 1 |
| Sâu | 16x24 | 21 | bò 4 hướng, hóa kén 4 frame | 1 |
| Cua đá | 16x24 | 21 | giả làm đá, bò 4 hướng, mất vỏ 4 frame | đá, dung nham, tím |
| Đầu sắt | 16x16 | 17 | đi 4 hướng | 1 |
| Người đá | 16x24 | 25 | giả làm đá, thức dậy 8 frame, đi 4 hướng | 1 |
| Quỷ bóng tối | 16x32 | 32 | đi 4 hướng | 1 |
| Thầy pháp bóng tối | 16x24 | 20 | đi 4 hướng (ô còn lại game chưa gọi) | 1 |
| Bộ xương | 16x32 | 24 | đi 4 hướng (ô còn lại game chưa gọi) | 1 |
| Mực bay | 16x16 | 22 | bay (ô còn lại game chưa gọi) | 1 |
| Chuột chũi | 16x24 | 10 | trồi lên, đánh, chui xuống | 1 |
| Xác ướp | 16x32 | 20 | đi 4 hướng, gục rồi đứng dậy 4 frame | 1 |
| Khủng long lửa | 32x32 | 28 | đi 4 hướng (ô còn lại game chưa gọi) | 1 |
| Rắn bay | 32x32 | 14 | bay 10 frame | 1 |

## 5. Người chơi (khó nhất)

- Thân: 4 sheet (nam, nữ, và bản đầu trọc mỗi loại), mỗi sheet 288x672, 291 ô có hình gồm thân và tay.
- Các lớp phủ phải khớp từng frame: tóc (2 sheet), áo, quần, phụ kiện, mũ, màu da, màu giày.
- Animation: đi, chạy, bê đồ đi/chạy, dùng cuốc/rìu, tưới nước, gieo hạt, gặt, chém, đâm, đỡ, bắn ná,
  câu cá, đãi cát, cắt lông, vắt sữa, ăn, uống, khoe đồ, mừng, mệt, ngất, ốm, thổi sáo gọi ngựa, biểu cảm.

## 6. Nhân vật đặc biệt và chim thú nhỏ

- Junimo (tinh linh rừng): 16x16, 64 frame; đi 8 frame x 4 hướng, giơ tay nhảy múa.
- Morris, Mr. Qi, Gấu, TrashBear; chân dung Ông nội và Gil.
- Chim thú nhỏ, chung sheet `critters.png`: chim, quạ, bướm, mòng biển, sóc, thỏ rừng, ếch, gõ kiến, cú, cua.

## Chưa cần vẽ

Có file ảnh nhưng tôi không thấy code chạy game gọi tới: quần áo mùa đông và đi biển của dân làng
(`_Winter`, `_Beach`), em bé, gấu mèo, quái bản `_dangerous`, quái núi lửa.
