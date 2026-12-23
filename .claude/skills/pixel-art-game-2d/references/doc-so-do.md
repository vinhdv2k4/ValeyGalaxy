# Lấy sơ đồ ô từ code

1. Tìm tên ảnh trong code, không tính đuôi: `grep -rn "TenAnh" Assets --include=*.cs`.
2. Ghi mọi khung cắt, kể cả khung tính theo thời gian. Ví dụ `new Rectangle(427 + 74 * (ms % 400 / 100), 480, 74, 42)` là 4 frame, mỗi frame 100 ms, bước 74px.
3. Ghi tọa độ dán và tỉ lệ. Tọa độ màn hình chia cho tỉ lệ ra pixel gốc: `(1080, 524)` ở tỉ lệ 4 là `(270, 131)`.
4. Xem thứ tự vẽ. Mảnh vẽ sau che mảnh trước, nên có vùng phải để trong suốt (ví dụ lỗ trên mặt bàn để thấy ngăn kéo).
5. So với vùng có hình trong ref. Hình nằm ngoài mọi khung cắt thì hoặc không dùng, hoặc còn code khác đang cắt.
6. Với ảnh đã cắt trong Unity, đọc `spriteSheet` trong .meta. Unity tính y từ dưới lên: `y_tren = cao_anh - y_unity - cao_o`.

## Kiểm tra trước khi chép đè

- Script dùng ảnh có đang bị tắt (`#if false`) không, có scene hay prefab nào trỏ tới GUID không. Nếu không thì báo: thay ảnh xong vẫn chưa thấy trong game.
- Có script Editor nào tự ghi đè ảnh hoặc icon không.
- Có bản theo ngôn ngữ (`TenAnh.ja-JP.png`...) không. Chúng vẫn là hình cũ.
- Import: Filter Mode Point, Compression None, Max Size không nhỏ hơn cạnh dài nhất.

## Mẫu layout.json

```json
{ "phong": [427, 0, 427, 240], "lua0": [427, 480, 74, 42], "lua1": [501, 480, 74, 42] }
```
