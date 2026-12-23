# Bài học từ các lần người dùng góp ý

| Người dùng nói | Lỗi thật | Cách làm đúng |
|---|---|---|
| "Sao không dùng ref intro có sẵn?" | Tự nghĩ ra cảnh mới | Mở ref và code trước, coi ref là sơ đồ |
| "Dựa vào code và ref tạo ảnh có sơ đồ y hệt, chỉ đổi phong cách" | Hiểu "mới" là đổi cả nội dung | Cùng món đồ, cùng tọa độ, nét vẽ mới |
| "Mặt bị lỗi" | Mặt quá nhỏ, mũi ở mép mặt, râu trùng màu gối | Phóng 5 lần rồi mới nộp. Mũi ở giữa, râu khác tông với nền sau nó |
| "Tay chỉ có 1 ngón" | Chỉ vẽ kỹ tay lúc cầm thư | Kiểm tra mọi tư thế, nhất là ô ít xuất hiện |
| "Ngón tay bị dính vào nhau" | Vẽ ngón bằng đường thẳng dày | Vẽ từng pixel: ngón dày 2px, khe tối 1px, chừa hở dưới ngón cái, đầu ngón so le |

## Cách nói chuyện hợp với việc này

- Đưa ảnh so sánh và GIF trước, giải thích ngắn sau.
- Người dùng chê thì nhận lỗi, nói lỗi ở đâu, sửa luôn rồi cho xem lại đúng chỗ đó.
- Ô nhỏ trong sheet thô (ví dụ mẩu miệng 18x18) dễ bị tưởng là lỗi. Nói trước đó là mảnh để code dán đè.
- Làm xong một ảnh thì nói ảnh tiếp theo là gì, gồm những phần nào.
- Việc cần người dùng quyết (tên game, tên công ty, chép đè) hỏi riêng một câu ở cuối.

## Lỗi hình hay gặp

- Tán cây giống bóng bàn hoặc trứng: thêm mép lượn và nụ nhỏ, đừng chỉ dùng hình tròn.
- Nền trời hở lỗ nhỏ giữa đám mây: đếm vùng trong suốt bị bao kín, phải bằng 0.
- Nhiều đèn chồng quầng sáng bị lóa: tính theo đèn gần nhất (`light_pools`).
- GIF nháy màu: dùng một bảng màu chung cho mọi frame.
- Râu, tóc, chăn sáng màu nằm cạnh nhau: thêm viền tối chỗ tiếp giáp.
