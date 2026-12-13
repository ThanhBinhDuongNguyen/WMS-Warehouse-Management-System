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

## Chứng cứ và lịch sử RMA — 12/12/2026

- RMA lưu serial/lý do trả hàng và lấy người thao tác từ session. Lịch sử đọc từ API, gồm người thật, thời gian và hành động; thao tác bị từ chối không đẩy UI sang bước mới.
- Operator/Supervisor tải chứng cứ PNG/JPEG/WebP/PDF tối đa 5 MiB; Viewer chỉ đọc/tải xuống. Backend kiểm tra định dạng, scope kho, CSRF và hash chống trùng; bytes lưu cùng DB local, chứng cứ chỉ thêm mới.
- API: `/api/wms/work-orders/{id}/evidence` (GET/POST), `/evidence/{evidenceId}` (GET), `/history` (GET). Migration `RmaEvidenceAndHistory` thêm bảng chứng cứ và liên kết audit, không reset DB.
- Kiểm chứng: 12 test backend, lint/build pass; 5 nhóm browser pass gồm lưu/reload/download đúng bytes, maker/checker độc lập, Viewer và 5 kích thước responsive. Migration được kiểm tra trên bản sao DB cũ.


## Nhận mù và chuỗi serial (local)

- Phiếu nhập mới không trả số kỳ vọng/ghi chú trước khi khóa lượt đếm đầu. Đếm lệch vượt dung sai tại **Cấu hình kho** cần người khác ghi lượt hai. QC dùng số đếm đã khóa; seal/kiện hỏng cần ảnh/biên bản và giám sát độc lập kết luận.
- Với hàng quản lý serial, bật checkbox khi tạo phiếu nhập và nhập đủ serial đạt QC. Serial không được nhận thành hàng mới nếu đã có trong chuỗi. Phiếu giao khai báo các serial trước bước lấy hàng; quét từng mã và đúng vị trí, đủ mã mới đóng gói/bàn giao.
- RMA phải khớp SKU, serial và đơn xuất gần nhất. Sai nguồn vào điều tra/cách ly, không nhập lại hàng bán. QC và định đoạt cần ảnh hoặc biên bản; người lập, người QC và người định đoạt độc lập. Lịch sử serial giữ các bước nhận, xuất, hoàn và điều chuyển.
- Điều chuyển hàng serial cần danh sách mã thực chuyển. Điều chỉnh lượng rời không được làm lệch chuỗi serial.
- Demo chỉ bật trong Development: SKU `DEMO-SERIAL-001`, serial `DEMO-SN-001`/`003`/`004` đang trong kho; `DEMO-SN-002` đã xuất theo `DEMO-SERIAL-ORDER`, có RMA `DEMO-SERIAL-RMA-001` chờ nhận. Đây là dữ liệu hư cấu. Chú ý safety buffer khi tạo phiếu xuất mới.
- Tài khoản: `operator` lập/nhận, `operator2` đếm lại hoặc QC, `supervisor` kết luận/định đoạt. Mật khẩu local: `WmsDemo!2026`.


## Điều chỉnh, kiểm kê và bù trừ

- Mọi thay đổi lượng đều chờ giám sát khác người lập. Lý do phải dẫn chứng nguồn kiểm kê/điều chỉnh; không dùng để ghi stock của SKU serial.
- Khi đã ghi sai một điều chỉnh/kiểm kê, mở đề nghị đã duyệt → nhập lý do → **Đề nghị điều chỉnh bù**. Hệ thống đảo đúng lượng movement gốc sau duyệt; giữ nguyên lịch sử và liên kết. Một movement chỉ có một bù đang chờ/đã duyệt. Nhập/xuất/hoàn phải theo chứng từ riêng, không đảo qua nút này.
- Thẩm quyền duyệt lượng lấy từ cấu hình từng người: `WmsUsers__0__AdjustmentLimit` (trị tuyệt đối delta, đơn vị cơ sở mỗi đề nghị). Thiếu cấu hình là 0; đổi ngưỡng làm phiên cũ hết hiệu lực. Backend kiểm lại lúc duyệt kể cả request trực tiếp.
- Tài khoản Development `supervisor` được cấp **1000 đơn vị giả lập** để test local. Đây là cấu hình demo, không phải ngưỡng vận hành thực tế. Khi triển khai cần cấp từng người theo chính sách đã giao.

Nhận mù mới ghi số đếm vào physical và quarantine trong cùng giao dịch; đếm lại chỉ ghi chênh lệch. QC đạt vẫn chờ put-away; put-away chỉ giải phóng lượng đạt khỏi quarantine, không tăng physical lần hai. Hàng bị loại tiếp tục cách ly; không hủy phiếu đã nhận để xóa tồn. Hồ sơ cũ chưa ghi physical giữ đường tương thích, không tự sửa lịch sử.

Sau khi QC chốt và phần đạt đã cất, người khác người lập/QC có thể chọn chứng từ đã tải lên → định đoạt → chốt bàn giao hàng loại tại hồ sơ nhận. Chỉ xuất đúng phần bị loại khỏi physical/quarantine; ghi một lần có version/audit. Với QC loại toàn bộ, xử lý trực tiếp từ QC hold. Bàn giao này không tự tạo refund, bút toán Finance hoặc ghi có NCC.


## F08 — chứng cứ QC, kết quả hoàn và đóng RMA

1. Tải chứng từ thật ở tab Chứng cứ, xác minh pháp nhân/shop/kênh/dòng đơn/tiền tệ trong **Tài chính và đóng RMA**. Định danh đã xác minh được khóa.
2. Chốt QC bằng người khác người lập và người nhận. Chuẩn bị gói bàn giao QC, chọn file; tải ZIP chứa manifest và đúng bytes/chữ ký SHA-256. Bản bổ sung nối gói trước, giữ mã yêu cầu hoàn gốc. "Sẵn sàng bàn giao" chưa phải đã gửi/nguồn đã tiếp nhận.
3. Local: giám sát ghi trạng thái/số tiền/thời điểm nguồn và file kết quả. Dùng đơn vị nhỏ nhất của tiền tệ; VND là đồng. WMS lưu Int64 không qua số thực JavaScript. Development chọn `RmaFinance:Processor=FIN` cho D2C; production phải chọn rõ. WMS không duyệt hay chi tiền.
4. `operator` lập/nhận, `operator2` QC, `supervisor` định đoạt/ghi kết quả, `supervisor2` đóng độc lập; mật khẩu chung `WmsDemo!2026`. Chỉ đóng sau Restocked/Disposed và kết quả COMPLETED đúng scope/phiên bản. Ngoại lệ cần chứng từ của người khác, cơ quan duyệt và mã quyết định có sẵn; nhập ticket chưa đủ.
5. Hoàn trước khi hàng về chỉ cập nhật phần tài chính. Đảo hoàn, claim mới chưa giải quyết hoặc sửa QC mở lại hồ sơ; không tự thay đổi stock. Lịch sử đóng/mở và mọi event nguồn được giữ.
6. Kết nối H12: cấu hình `RefundIntegration:InboundToken`, `WarehouseId`, `LegalEntityId`, `Source` (mặc định FIN), tùy chọn mảng `Shops`. POST `/internal/contracts/H12/events` với Bearer token và schema H12 r2. ACK `postingRef=WMS-PROJECTION:<eventId>` chỉ là biên nhận projection, không phải bút toán/chi tiền. Khi đã có dữ liệu local, chuyển writer qua **Cấu hình nguồn**, đối chiếu mã RMA/checkpoint và checker duyệt; không bật đồng thời hai nguồn.
