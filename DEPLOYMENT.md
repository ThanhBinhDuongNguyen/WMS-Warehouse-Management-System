# Triển khai độc lập WMS

## Cấu hình

- Cấp cấu hình backend qua `APP_CONFIG_ENV_FILE`, mặc định `.env.production.local` đã được bỏ qua trong Git. Khi triển khai qua công cụ quản lý container, cấp các khóa tương đương từ kho bí mật.
- Tài khoản và phạm vi ban đầu cần `WmsUsers__0__Username`, `WmsUsers__0__PasswordHash`, `WmsUsers__0__Role=Supervisor`. Tăng chỉ số `__0__` để bổ sung tài khoản.
- `PasswordHash` dùng định dạng ASP.NET Core Identity PasswordHasher V3. Tạo hash bằng `new PasswordHasher<string>().HashPassword(username, password)` trong một công cụ nội bộ có nhập mật khẩu ẩn. Chỉ cấp hash qua cấu hình backend.
- Đặt `APP_TLS_CERT_FILE` trỏ tới chứng chỉ backend PKCS12 trên host. Cấp `Kestrel__Certificates__Default__Password` trong cấu hình backend. Đặt reverse proxy HTTPS chuyển `/api/` tới cổng TLS backend `5418` và các tuyến khác tới frontend. Giữ nguyên host công khai khi proxy và xác minh chứng chỉ backend. Cả hai cổng bind loopback mặc định.
- Dùng một replica backend với volume bền vững `/app/data`. Lưu cùng volume cả dữ liệu và khóa phiên. Sao lưu trước khi cập nhật, và khôi phục thử vào volume riêng. Nếu sao lưu ở mức file, dừng backend trước khi sao chép toàn bộ volume để giữ nhất quán các file SQLite.

```powershell
docker compose -f docker-compose.yml -f compose.production.yaml config --quiet
docker compose -f docker-compose.yml -f compose.production.yaml up -d --build --wait
docker compose -f docker-compose.yml -f compose.production.yaml ps
```

## Nghiệm thu

Kiểm tra endpoint backend `/health` trả 200. Mở frontend qua HTTPS. Kiểm tra đăng nhập thành công với tài khoản đã cấp, đăng nhập sai bị từ chối, và dữ liệu vẫn còn sau khi khởi động lại backend.

Tạo thêm Operator và Viewer. Kiểm tra nhập kho, QC, put-away, giữ tồn, xuất kho và RMA trên dữ liệu staging.

## Phần cần cấu hình thêm

Tích hợp OMS là tùy chọn khi chạy riêng.

Kết nối Procurement cũng tắt mặc định. Khi bật, cấp `ProcurementIntegration__Enabled=true`, `ProcurementIntegration__InboundToken`, `ProcurementIntegration__OutboundToken`, `ProcurementIntegration__LegalEntityId`, `ProcurementIntegration__WarehouseId`, `ProcurementIntegration__ReceivingLocation` và `ProcurementIntegration__H02Endpoint`. URL H02 trỏ đến `/internal/contracts/H02/events` của Procurement. H01 vào WMS qua `/internal/contracts/H01/commands`. Điểm nhận dùng vị trí được cấu hình; SKU phải có trong danh mục WMS. Phiếu giữ số đặt trên server, nhân viên nhập số đếm và số loại. Việc cất hàng chỉ mở sau khi Procurement chấp nhận QC.

WMS nhận thao tác sửa và hủy từ Procurement qua `/internal/contracts/H01/changes` với cùng phạm vi và token vào. Đề nghị đã đối chiếu sẽ giữ phiếu chưa QC ở kho cho đến khi Procurement xác nhận áp dụng hoặc hủy đề nghị. Việc cất hàng đã qua QC và đã được Procurement xác nhận vẫn chạy. Sửa đơn đã bắt đầu kiểm hàng cần đối chiếu riêng. Hủy sau khi nhận chỉ áp dụng cho số lượng còn mở theo EA.
