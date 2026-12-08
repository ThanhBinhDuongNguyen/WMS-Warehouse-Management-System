# Quy tắc tồn và bàn giao kho

WMS theo dõi tồn theo SKU và vị trí trong một kho. Mỗi instance phục vụ một kho. Tồn giữ và tồn cách ly nằm trong tồn vật lý nhưng không dùng để cấp cho đơn khác.

| Luồng | Bước | Tác động tồn |
| --- | --- | --- |
| Nhập | Scheduled → QcPending → ReadyToPutAway | Chưa cộng tồn bán được |
| Nhập | ReadyToPutAway → PutAway | Cộng tồn đúng SKU và vị trí một lần |
| Xuất | Reserved → Picking → Packed | Giữ tồn, số lượng vật lý giữ nguyên |
| Xuất | Packed → HandedOver | Giảm đồng thời tồn vật lý và tồn giữ |
| Xuất | Huỷ trước khi bàn giao | Giải phóng tồn giữ |
| Hoàn | AwaitingReceipt → PhysicallyReceived → QcAccepted hoặc QcHold | Cộng tồn vật lý vào cách ly ở bước nhận |
| Hoàn | Restocked | Giải phóng cách ly sau QC đạt |
| Hoàn | Disposed | Xuất hàng bị loại khỏi tồn cách ly và tồn vật lý |

API giữ nguyên route chuyển trạng thái. Chứng từ cũ ở ReadyToPutAway hoặc Packed đã ghi sổ được chuyển sang trạng thái hoàn tất tương ứng khi migrate, không phát sinh bút toán tồn mới. Một SKU có nhiều vị trí cần chỉ rõ vị trí khi điều chỉnh, kiểm kê, đặt mức bổ sung và đề xuất bổ sung. Mã quét phải khớp chứng từ, SKU hoặc serial đã khai báo.

## Bàn giao OMS

`POST /api/wms/integrations/oms/releases` nhận lệnh gồm `warehouseId`, `releaseId`, `releaseVersion`, `demandId` và `lines` chứa `demandLineId`, `skuId`, `location`, `qty`. Số lượng là số nguyên dương, đơn vị EA. Bản thử nghiệm yêu cầu khai báo vị trí xuất rõ ràng; không tự chia một dòng ra nhiều vị trí.

Gửi lại cùng lệnh trả về các phiếu đã tạo. Cùng mã phát hành với nội dung khác trả 409. Thiếu tồn ở một dòng sẽ không ghi phiếu hay giữ tồn ở bất kỳ dòng nào. `GET /api/wms/integrations/oms/releases/{releaseId}` trả trạng thái theo từng dòng. Hai route cần bearer token do người vận hành cài qua `OmsIntegration__Token` và kho hợp lệ qua `OmsIntegration__WarehouseId`. Route chỉ hoạt động khi cả hai cấu hình có giá trị.

Chạy kiểm tra health và điều kiện xác thực bằng `postman collection run postman/collections/warehouse-pilot --no-report-events`. Kiểm thử nghiệp vụ trên hai dịch vụ thật nằm ở `Noxus-V3/scripts/test-warehouse.mjs`.
