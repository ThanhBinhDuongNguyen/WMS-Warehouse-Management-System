# Đề xuất nhập theo thời gian chờ

Trong Tồn kho, mở SKU tại đúng vị trí rồi chọn Tạo đề xuất bổ sung. Nhập nhu cầu trung bình/ngày, số ngày chờ, tồn an toàn và số hàng chắc chắn về trong thời gian chờ. Thêm số ngày cần phủ sau khi hàng về, số mua tối thiểu và quy cách đóng gói. Kết quả là gợi ý có thể tạo thành đề xuất nháp.

`POST /api/wms/replenishments/plan` đọc số dư mới nhất theo `sku` và `location`. Các trường tính là `averageDailyDemand`, `leadDays`, `safetyStock`, `confirmedIncoming`, `coverageDays`, `minimumOrder`, `packSize`. API trả 400 khi giả định hoặc vị trí không hợp lệ. Tính toán không giữ hay sửa tồn, không tự tạo chứng từ mua.

Vị thế tồn = tồn vật lý − giữ chỗ − cách ly + hàng chắc chắn về. Tồn an toàn được cộng vào điểm đặt lại và tồn mục tiêu đúng một lần. Khi vị thế tồn chạm hoặc thấp hơn điểm đặt lại và thiếu so với mục tiêu, lượng mua được nâng lên theo số lượng tối thiểu rồi làm tròn lên theo gói.

Nhu cầu và lịch hàng về do người dùng xác nhận. Chỉ đưa vào số hàng sẽ về đúng cửa sổ thời gian chờ. Đề xuất nháp sử dụng luồng duyệt cục bộ hiện có.
