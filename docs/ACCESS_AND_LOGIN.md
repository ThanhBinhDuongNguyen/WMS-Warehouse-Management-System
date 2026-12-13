# Đăng nhập và phân quyền — Kho & hàng hoàn

Ứng dụng đăng nhập độc lập. Login, sidebar, header tài khoản và logout dùng cùng format OMS; không cần dịch vụ identity chung.

## Dùng local

1. Chạy FE/BE theo README hoặc START-LOCAL.cmd.
2. Chọn `admin` tại màn đăng nhập. Mật khẩu demo Development: `WmsDemo!2026`.
3. Mở **Tài khoản & phân quyền → Tạo tài khoản**; chọn vai trò, phạm vi dữ liệu và quyền xem/thao tác từng màn.
4. Đăng nhập bằng tài khoản mới trong cửa sổ riêng. Chỉ menu được cấp mới xuất hiện; URL/API ngoài quyền bị chặn.

Admin khóa/mở tài khoản, đổi vai trò/quyền/phạm vi, reset mật khẩu trong popup sửa. Mật khẩu trống khi sửa nghĩa là giữ nguyên. Thay đổi thu hồi cookie cũ; tài khoản cần đăng nhập lại. Viewer chỉ được xem. Các chặn nghiệp vụ/người lập-người duyệt và hạn mức vẫn được kiểm tra ở backend.

Phạm vi được chọn trong scope của Admin; không cấp vượt phạm vi/hạn mức Admin đang có. Một quyền xem bao gồm dữ liệu tham chiếu cần để màn hoạt động, không cấp quyền ghi vào chức năng liên quan. Mỗi nhân viên có username/actor riêng dù cùng vai trò.

## Dữ liệu và test

Hai bảng `access_accounts`, `access_audit` nằm trong database của ứng dụng, được tạo khi truy cập chức năng. Mật khẩu lưu bằng PasswordHasher; audit không lưu mật khẩu/hash. Tài khoản hệ thống/demo trong cấu hình được giữ riêng; UI quản lý tài khoản nhân viên tạo mới. Khi backup cần giữ cả database.

Sau khi FE/BE chạy, từ thư mục repo:

```cmd
node scripts/test-access.mjs
```

Test tạo một tài khoản `demo.staff.*`, kiểm tra quyền/phạm vi, reset/thu hồi phiên và khóa lại tài khoản thử. Dùng `ACCESS_TEST_BASE_URL`, `ACCESS_ADMIN_USER`, `ACCESS_ADMIN_PASSWORD` nếu khác cấu hình local. Đợt kiểm chứng tự động dùng database tách trong artifacts, không migrate database người dùng.

Các file `PrototypeAccess.cs`, `ModuleAccessRegistration.cs`, `src/access/` được lưu riêng ngay trong repo; clone repo không phụ thuộc folder design-system của workspace.
