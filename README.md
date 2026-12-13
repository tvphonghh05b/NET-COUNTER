# InternetMonitor (ETW IPv4 + IPv6)

Phần mềm theo dõi lưu lượng Internet trên Windows viết bằng C# (.NET 8 WinForms) sử dụng Windows ETW (`Microsoft.Diagnostics.Tracing.TraceEvent`).

## Tính năng chính
- Đo trực tiếp cả **IPv4 và IPv6** (TCP + UDP) ở cấp Kernel (Windows ETW).
- Tự động tách riêng **Lưu lượng Internet** và **Lưu lượng LAN** (không cộng nhầm SMB/NAS/thiết bị nội bộ vào tổng Internet).
- Cho phép cấu hình **IP Proxy nội bộ (ép tính vào Internet)** và **IP ngoại lệ (ép tính vào LAN)** theo `IP` hoặc `IP:Port`.
- Tự động cộng dồn từ ngày 01 đầu tháng, lưu lịch sử theo ngày/tháng/ứng dụng an toàn khi tắt máy.
- Xuất báo cáo **Excel (`.xlsx` gồm 3 sheet)** và **CSV (UTF-8 BOM)**.
- Tự khởi động cùng Windows qua Task Scheduler (không bị UAC chặn).

## Biên dịch tự động trên GitHub Actions
1. Tải toàn bộ mã nguồn (bao gồm thư mục `.github/workflows/build.yml`) lên kho GitHub.
2. Mở tab **Actions** → chọn workflow **Build InternetMonitor EXE** → tải tệp trong mục **Artifacts** (`InternetMonitor-win-x64`).
