# WMS / RMA: dữ liệu test local

Tại thư mục repo, chạy:

```cmd
START-LOCAL.cmd
```

Lệnh mở hai cửa sổ FE/BE. Đợi backend báo Now listening, rồi mở http://localhost:3214.
Nếu đã chạy phiên bản cũ, dừng các terminal cũ bằng Ctrl+C trước khi chạy launcher.
Có thể chạy `start-backend.cmd` và `start-frontend.cmd` ở hai tab CMD riêng.
API: http://localhost:5118. Yêu cầu .NET SDK 10, Node/npm; lần cài dependency đầu cần mạng.

## Tài khoản, scope và dữ liệu

Đăng nhập `supervisor` / `WmsDemo!2026`. operator và viewer dùng cùng mật khẩu.
Lọc SKU/mã phiếu bắt đầu bằng `DEMO-`.

Bổ sung 12 dòng tồn tại 6 vị trí DEMO-01..06, 8 phiếu nhập/xuất, 5 phiếu RMA đang chờ nhận thực tế.
Có hàng dưới ngưỡng, hết tồn và cách ly. RMA chưa nhận/QC không làm tăng tồn.
Phiếu xuất demo bắt đầu ở Reserved; khi chuyển Picking, WmsService giữ tồn theo quy tắc sẵn có.
Tất cả dữ liệu tồn, movement, replenishment và phiếu cũ được giữ.

Database local đã có migration WarehouseWorkflow trong repo chưa áp dụng. Khi khởi động ngày 09/12/2026, migration thêm StockHold và đổi nhãn 2 phiếu Receipt đã StockPosted từ ReadyToPutAway (2) sang PutAway (13).
Số lượng tồn và movement cũ không thay đổi. Backup trước migration được lưu ngoài repo.

## Cách seed hoạt động

- Chỉ bộ demo mới khi Development **và** `DemoData__Enabled=true`. Launcher đã đặt hai giá trị này.
- Marker `ui-demo-v1` ngăn tạo lại dữ liệu sau restart. Không reset DB và không đổi ngày lịch sử mỗi lần chạy.
- `DEMO-*` / `UI-DEMO-*` nhận diện dữ liệu giả lập. Các backend chưa tự đồng bộ liên phân hệ; SKU/mã tham chiếu giúp đối chiếu thủ công, không chứng minh đã có tích hợp live.
- Tắt flag chỉ ngăn nạp vào DB mới, không xóa dữ liệu đã nạp. Muốn test từ đầu, dùng ConnectionStrings/DataPath trỏ DB khác; không xóa DB đang dùng.
- Production không nạp bộ demo mới, kể cả flag bật. Các seed nhỏ có sẵn trước đó vẫn theo hành vi gốc của repo.
- Source và lệnh chạy đều nằm trong repo này; clone repo riêng không cần đường dẫn ngoài repo để seed.
