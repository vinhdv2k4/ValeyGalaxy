# Dùng một máy tính làm server cho người chơi qua Internet (Cloudflare Tunnel)

Máy server chạy backend và `cloudflared`. Cloudflare cấp một địa chỉ `https://...` công khai và
chuyển mọi kết nối vào backend trên máy này. Không cần mở cổng router, không cần IP tĩnh.

```
Người chơi (game .exe) --HTTPS--> Cloudflare --đường hầm--> cloudflared --> http://127.0.0.1:5055 (backend)
```

## 1. Chuẩn bị máy server (làm một lần)

1. Cài **.NET SDK 10**: https://dotnet.microsoft.com/download
2. Cài **cloudflared** (Windows): `winget install --id Cloudflare.cloudflared`
3. Lấy mã nguồn project về máy (cả thư mục `Backend/` và `Assets/Content/Data/`).
4. Cài đặt nguồn điện để máy **không tự ngủ** khi đang làm server.

## 2. Mỗi lần mở server

Cửa sổ PowerShell thứ nhất (tại thư mục gốc project):

```powershell
powershell -ExecutionPolicy Bypass -File tools\server\start-server.ps1
```

- Script hỏi **mật khẩu admin** (ít nhất 12 ký tự), build backend bản Release rồi chạy ở chế độ
  Production với SQLite tại `Backend\server-data\game.db`.
- Có thể đặt sẵn biến môi trường `DOAN_ADMIN_PASSWORD` để khỏi phải nhập.
- Tài khoản admin (`admin`) chỉ được tạo lần đầu. Đổi mật khẩu sau này không ghi đè tài khoản đã có.

Cửa sổ PowerShell thứ hai:

```powershell
cloudflared tunnel --url http://127.0.0.1:5055
```

`cloudflared` in ra một địa chỉ dạng `https://ten-ngau-nhien.trycloudflare.com`. Kiểm tra bằng
trình duyệt: `https://ten-ngau-nhien.trycloudflare.com/api/health` phải trả về `{"status":"ok"}`.

## 3. Cấu hình máy người chơi

Đặt file **`server-url.txt`** cạnh file `.exe` của game, nội dung một dòng:

```
https://ten-ngau-nhien.trycloudflare.com
```

- Chỉ địa chỉ `https://` được chấp nhận (game từ chối HTTP tới máy khác).
- Bản build Release đọc file này khi mở game; bản Editor/Debug dùng tham số `-api=...` như cũ.

## 4. Địa chỉ cố định (khuyên dùng cho buổi demo)

Địa chỉ `trycloudflare.com` **đổi mỗi lần** chạy lại `cloudflared`, khi đó phải sửa lại
`server-url.txt` trên mọi máy. Muốn địa chỉ cố định:

1. Mua một tên miền và thêm vào Cloudflare (gói Free).
2. `cloudflared tunnel login`
3. `cloudflared tunnel create doan-game`
4. `cloudflared tunnel route dns doan-game game.ten-mien-cua-ban.com`
5. Chạy: `cloudflared tunnel run --url http://127.0.0.1:5055 doan-game`

Từ đó `server-url.txt` luôn là `https://game.ten-mien-cua-ban.com`.

## 5. Lưu ý bảo mật và vận hành

- Backend chỉ nghe `127.0.0.1`: người ngoài chỉ vào được qua đường hầm (HTTPS), không vào thẳng máy.
- **Không** chạy server bằng profile Development (`dotnet run`) khi mở ra Internet: chế độ đó tạo
  admin với mật khẩu mặc định.
- Giới hạn tốc độ gọi API theo từng người chơi vẫn hoạt động đúng qua `cloudflared` (cùng máy).
- Sao lưu: tắt server rồi chép cả thư mục `Backend\server-data\` (gồm `game.db`, `game.db-wal`,
  `game.db-shm` và `hash-secret.txt`). **Mất `hash-secret.txt` là hỏng dữ liệu đất đã ký**, nên
  luôn giữ nó cùng database.
- Đường hầm nhanh (`trycloudflare`) là bản thử nghiệm của Cloudflare, không cam kết độ ổn định;
  dùng đường hầm có tên (mục 4) cho buổi bảo vệ.
- Trễ mạng: vị trí người chơi gửi 10 lần/giây qua HTTPS; nên thử với 2–3 máy ở mạng khác nhau
  trước buổi demo.
