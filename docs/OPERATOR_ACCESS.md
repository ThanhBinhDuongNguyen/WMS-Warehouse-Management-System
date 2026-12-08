# Quyền vận hành kho

Frontend và API người dùng dùng cùng origin qua proxy Next.js. Tài khoản trong `WmsUsers` theo cấu hình của từng instance kho. Khi cần cấp quyền cho kho khác, dùng instance và cấu hình của kho đó.

| Vai trò | Thao tác |
| --- | --- |
| Viewer | Đọc tồn, chứng từ, lịch sử và báo cáo. |
| Operator | Quyền Viewer, tạo/sửa/quét/chuyển bước phiếu và tính hoặc tạo đề xuất bổ sung nháp. |
| Supervisor | Quyền Operator, điều chỉnh/kiểm kê/điều chuyển tồn, sửa chính sách và gửi/hủy đề xuất bổ sung. |

## Hợp đồng API

1. `GET /api/wms/auth/csrf` trả `{ requestToken }` và đặt cookie antiforgery. Gửi token trong header `X-CSRF-TOKEN` cho login, logout và mọi request ghi của người dùng.
2. `POST /api/wms/auth/login` nhận `{ username, password }`. Thành công trả `{ username, role }` và đặt cookie HTTP-only. Lấy token CSRF mới sau khi đăng nhập.
3. `GET /api/wms/auth/me` trả phiên hiện tại. `POST /api/wms/auth/logout` trả 204 và xóa phiên.
4. API vận hành trả 401 khi thiếu phiên, 403 khi thiếu quyền và 400 khi thiếu hoặc sai token CSRF. Login giới hạn lần thử theo IP; máy chủ trả 429 khi vượt ngưỡng.
5. Cầu nối `/api/wms/integrations/oms/releases` dùng bearer token riêng, độc lập với phiên của nhân viên. `GET /health` dùng kiểm tra kết nối cơ sở dữ liệu và truy cập được trước khi đăng nhập.

Trong Development, khi chưa khai báo `WmsUsers`, dùng `viewer`, `operator` hoặc `supervisor` với mật khẩu demo `WmsDemo!2026`. Production cần `WmsUsers__0__Username`, `WmsUsers__0__PasswordHash` và `WmsUsers__0__Role`. Mật khẩu dùng định dạng ASP.NET Core `PasswordHasher<T>`. Dùng secret của môi trường triển khai và một URL HTTPS cho frontend. Đặt `WmsSecurity__DataProtectionPath` trỏ đến thư mục ghi được trên volume được bảo vệ nếu cần giữ phiên qua lần khởi động lại.
