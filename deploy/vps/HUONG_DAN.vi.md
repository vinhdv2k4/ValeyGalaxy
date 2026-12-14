# Đưa GameBackend lên VPS thuê ngoài

Một VPS Ubuntu chạy 3 container: **PostgreSQL** (dữ liệu), **GameBackend** (API .NET 10) và **Caddy** (tự xin và gia hạn chứng chỉ HTTPS). Sau khi cài, máy cá nhân có thể tắt. Đây là phương án thay cho Railway (`Backend/RAILWAY_DEPLOY.vi.md`); hai cách dùng cùng `Dockerfile.railway`.

## 1. Thuê VPS

| Mục | Chọn |
|---|---|
| Hệ điều hành | **Ubuntu 24.04 LTS** (hoặc 22.04 / Debian 12) |
| Cấu hình | Tối thiểu 1 vCPU / 1 GB RAM; nên **2 vCPU / 2 GB RAM**, ổ ≥ 25 GB |
| Vị trí | Việt Nam hoặc **Singapore** (độ trễ thấp cho người chơi ở VN) |
| Đăng nhập | User `root` + mật khẩu, hoặc SSH key (tiện hơn, không phải gõ mật khẩu) |

Nhà cung cấp nào cũng được, miễn là cấp **IP công khai** và cho mở cổng 80/443. Ghi lại **IP** và **mật khẩu root**. Nếu nhà cung cấp có firewall trên web (Security Group), mở **22, 80, 443**.

## 2. (Tuỳ chọn) Tên miền

- **Có tên miền:** tạo bản ghi DNS `A`, ví dụ `game.tenmien.com → IP VPS`, đợi vài phút cho DNS cập nhật.
- **Không có:** bỏ qua bước này. Script tự dùng `<ip>.sslip.io` (ví dụ `203-0-113-10.sslip.io`), một tên miền miễn phí luôn trỏ về IP đó, và vẫn có HTTPS thật. Nhược điểm: đổi VPS (đổi IP) thì đổi URL và phải build lại game.

## 3. Cài đặt (một lệnh, chạy trên máy Windows của bạn)

Mở PowerShell tại `D:\DoAn\DoAN`:

```powershell
# Không có tên miền:
powershell -ExecutionPolicy Bypass -File ./deploy/vps/upload.ps1 -Server root@IP_VPS

# Có tên miền:
powershell -ExecutionPolicy Bypass -File ./deploy/vps/upload.ps1 -Server root@IP_VPS -Domain game.tenmien.com
```

Lần đầu SSH hỏi `Are you sure you want to continue connecting` thì gõ `yes`, rồi nhập mật khẩu root (2 lần: scp và ssh). Script sẽ:

1. Đóng gói **chỉ** source backend và các JSON mà backend cần (khoảng 150 file, chưa tới 1 MB). Không gửi Unity Library, database local hay `appsettings.Local.json`. Code đang sửa dở chưa commit **vẫn được gửi**, không cần push GitHub.
2. Trên VPS: cài Docker, bật firewall (22/80/443), tạo 2 GB swap, sinh file bí mật `/opt/valeygalaxy/.env` (mật khẩu DB, `SECURITY_HASH_SECRET`, tài khoản admin), cài backup hằng ngày, build và chạy.
3. Chờ tới khi `https://DOMAIN/api/health/ready` trả `{"status":"ready"}` rồi in ra **READY**. Lần build đầu mất khoảng 3–8 phút.

**Chép lại dòng `admin login: admin / ...`** in ra lần đầu: đó là tài khoản admin trong game. Xem lại bất cứ lúc nào bằng `ssh root@IP_VPS cat /opt/valeygalaxy/.env`.

> Sao lưu file `/opt/valeygalaxy/.env` vào password manager. **Không bao giờ đổi** `SECURITY_HASH_SECRET` hay `POSTGRES_PASSWORD` sau lần chạy đầu: đổi sẽ làm hỏng ID đất đã ký / mất kết nối DB.

## 4. Gắn URL vào game và build Release

```powershell
./Backend/set-production-url.ps1 -BaseUrl https://DOMAIN
```

Sau đó mở Unity, build Windows **tắt Development Build** (chi tiết ở mục 6 của `Backend/RAILWAY_DEPLOY.vi.md`; phần đó dùng chung cho cả hai cách).

## 5. Kiểm tra

```powershell
./Backend/verify-online.ps1 -BaseUrl https://DOMAIN -Phase BeforeRestart
ssh root@IP_VPS vg restart api
./Backend/verify-online.ps1 -BaseUrl https://DOMAIN -Phase AfterRestart
```

Cả hai bước PASS nghĩa là đăng ký, đăng nhập và dữ liệu vẫn còn sau khi restart. Sau đó thử 2 máy ở 2 mạng khác nhau như mục 8 của tài liệu Railway.

## 6. Cập nhật code về sau

```powershell
powershell -ExecutionPolicy Bypass -File ./deploy/vps/upload.ps1 -Server root@IP_VPS -UpdateOnly
```

Lệnh này build lại API với code mới; database, chứng chỉ và `.env` được giữ nguyên. Người chơi bị gián đoạn khoảng vài giây khi container mới khởi động.

## 7. Vận hành (chạy trên VPS sau khi `ssh root@IP_VPS`)

`vg` là lệnh tắt cho `docker compose` của stack này, do script setup cài sẵn.

| Việc | Lệnh |
|---|---|
| Xem log API | `vg logs -f --tail=100 api` |
| Trạng thái | `vg ps` |
| Restart API | `vg restart api` |
| Backup ngay | `valeygalaxy-backup` (tự chạy 03:30 mỗi ngày, giữ 14 bản tại `/opt/valeygalaxy/backups`) |
| Khôi phục | `gunzip -c /opt/valeygalaxy/backups/FILE.sql.gz \| vg exec -T postgres psql -U game -d game` (nên làm trên DB trống) |
| Tải backup về máy | `scp root@IP_VPS:/opt/valeygalaxy/backups/FILE.sql.gz .` (chạy trên Windows) |
| Đổi tên miền | `bash /opt/valeygalaxy/src/deploy/vps/server-setup.sh game.tenmien-moi.com`, sau đó build lại game với URL mới |

Backup nằm cùng VPS: VPS mất thì backup cũng mất. Thỉnh thoảng tải một bản về máy, hoặc bật tính năng snapshot của nhà cung cấp.

## 8. Lỗi thường gặp

- **Không READY, log Caddy báo lỗi chứng chỉ:** DNS chưa trỏ đúng IP, hoặc cổng 80/443 bị chặn ở firewall web của nhà cung cấp. Sửa xong chạy lại `bash /opt/valeygalaxy/src/deploy/vps/deploy.sh`.
- **Build bị kill / hết RAM:** VPS 1 GB phải có swap (script tự tạo). Kiểm tra bằng `free -h`.
- **API khởi động rồi thoát:** xem log API, thường do thiếu hay sai biến trong `.env`.
- **429 khi đăng nhập:** auth giới hạn 10 request/phút cho mỗi IP; đợi 60 giây.

## Các file trong thư mục này

| File | Chạy ở đâu | Vai trò |
|---|---|---|
| `upload.ps1` | Windows | Đóng gói, gửi lên VPS, chạy setup/deploy |
| `server-setup.sh` | VPS | Cài lần đầu (Docker, firewall, swap, `.env`, cron backup) rồi deploy |
| `deploy.sh` | VPS | Build và chạy lại stack, chờ READY |
| `backup.sh` | VPS (cron) | `pg_dump` nén hằng ngày, giữ 14 bản |
| `docker-compose.yml` | VPS | PostgreSQL + API + Caddy; chỉ Caddy mở cổng ra ngoài |
| `Caddyfile` | VPS | HTTPS tự động, chuyển tiếp tới `api:8080` |
