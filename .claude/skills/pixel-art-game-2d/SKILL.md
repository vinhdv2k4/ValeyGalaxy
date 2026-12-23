---
name: pixel-art-game-2d
description: Vẽ lại hoặc sửa pixel art, sprite sheet, UI, cảnh intro cho game 2D Unity bằng Python và Pillow theo ảnh ref. Giữ y hệt sơ đồ ô mà code đang cắt, chỉ đổi phong cách vẽ. Dùng khi người dùng muốn "gen ảnh", "vẽ lại sheet", "đổi phong cách nhưng giữ sơ đồ", thay asset có bản quyền bằng hình riêng, hoặc sửa mặt, tay, nút, icon pixel. Không dùng dịch vụ tạo ảnh trả phí.
---

# Vẽ lại pixel art theo đúng sơ đồ

**Ý chính:** ảnh mới phải thay thẳng vào chỗ ảnh cũ mà không sửa một dòng code nào. Cùng kích thước, cùng tọa độ ô, cùng món đồ trong từng ô. Chỉ nét vẽ, màu và thiết kế nhân vật là mới.

"Làm intro mới" hay "gen lại UI" gần như luôn có nghĩa này, không phải tự nghĩ ra một cảnh khác. Chưa chắc thì hỏi một câu trước khi vẽ.

## Các bước

1. **Đọc code trước, xem ảnh sau.** Tìm tên ảnh trong code, ghi lại mọi `Rectangle`/tọa độ cắt, số frame, thời gian mỗi frame và chỗ dán. Lưu thành `layout.json`: `{"ten_o": [x, y, w, h]}`, y tính từ trên xuống. Cách làm ở [references/doc-so-do.md](references/doc-so-do.md).
2. **Mở ảnh ref ra xem**, phóng 4 lần bằng Nearest Neighbor, xem từng vùng. Ghi lại vị trí từng món theo pixel gốc.
3. **Tạo thư mục làm việc ngoài `Assets`** (ví dụ `ArtGen/` với `scripts/`, `sheets/`, `compare/`, `backup/`). Không ghi gì vào `Assets` cho đến khi được duyệt.
4. **Làm một sheet mẫu**, xuất ảnh so ref và mới, chờ duyệt phong cách. Sau đó mới làm tiếp, tối đa 5 ảnh mỗi đợt.
5. **Vẽ, mở ra xem, sửa.** Ít nhất 2 vòng. Mặt và tay phải phóng 5 đến 8 lần mới thấy lỗi. Chưa mở ảnh thì không được nói là đẹp.
6. **Dựng lại cảnh như trong game**: ghép các ô theo đúng tọa độ và thời gian trong code, xuất PNG và GIF. Nói rõ đây là mô phỏng nếu chưa chạy trong Unity.
7. **Chạy `scripts/check_sheet.py`**, báo số liệu thật và nói thẳng chỗ nào còn yếu.
8. **Được duyệt mới chép đè**, bằng `scripts/install_sheet.py`: sao lưu ảnh và .meta trước, giữ nguyên .meta và GUID.

## Luật bắt buộc

- Chỉ học cách vẽ từ ref. Không chép, cắt ghép hay đổi màu sprite của ref. Nhân vật, con vật, logo, khẩu hiệu, chữ trên giấy đều phải là của riêng mình.
- Giữ nguyên tên file, kích thước ảnh, vị trí ô, số frame, pivot, .meta, GUID.
- Vẽ ở độ phân giải gốc. Phóng to chỉ dùng Nearest Neighbor. Không khử răng cưa. Alpha chỉ 0 hoặc 255, trừ bóng và ánh sáng nếu ref cũng có.
- Hình không tràn sang ô khác. Chân và điểm gắn giữ nguyên chỗ.
- Không sửa ảnh ngoài danh sách đã duyệt.

## Cách vẽ

- Viền 1px màu tối ngả tím hoặc nâu, không dùng đen tuyền. Mỗi chất liệu 3 đến 4 mức màu phẳng.
- Cả bộ dùng chung một bảng màu. Mỗi cảnh một tông để kể chuyện, ví dụ phòng ông nội ấm, văn phòng lạnh.
- Mặt, tay, con vật nhỏ: vẽ bằng bản đồ ký tự (`art()` trong pixkit), từng pixel một. Đừng ghép từ hình tròn và đường thẳng.
- Kiến trúc, đồ vật, đèn: vẽ bằng đa giác và vùng sáng chia bậc.
- Phối cảnh phức tạp: vẽ một nửa rồi phản chiếu bằng hàm đổi tọa độ x.

## Mảnh dán chồng (miệng, tay, lửa, mắt)

Đừng vẽ rời. Viết hàm vẽ cả cảnh nhận trạng thái, ví dụ `room(mouth=1)`, rồi cắt đúng ô đó ra. Mảnh cắt tự khớp với nền. Hàm `overlays()` trong pixkit làm việc này và báo lỗi nếu trạng thái làm đổi pixel ngoài ô.

## Tài liệu và công cụ

- [references/bai-hoc.md](references/bai-hoc.md): góp ý thật của người dùng, nguyên nhân và cách sửa. Đọc trước khi vẽ nhân vật.
- [references/doc-so-do.md](references/doc-so-do.md): cách lấy sơ đồ từ code và lỗi hay gặp với Unity.
- `scripts/pixkit.py`: hàm vẽ dùng lại, tách mảnh động, xuất GIF không nháy màu.
- `scripts/check_sheet.py new.png ref.png layout.json --compare out.png`: kiểm tra và xuất ảnh so sánh.
- `scripts/install_sheet.py new.png Assets/.../Anh.png thu_muc_backup`: sao lưu rồi thay ảnh.
- `examples/`: mã vẽ thật của các sheet đã làm (intro, mây, phòng ông nội, văn phòng). Muốn chạy thì chép vào `ArtGen/scripts/` cạnh `Assets`. `sheet_jojacorps.py` cho thấy cách ghép cả sheet.

Cần Python 3.10 trở lên: `pip install pillow numpy`.
