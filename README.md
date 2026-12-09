## Chay local voi du lieu demo

Xem [LOCAL-DEMO.md](LOCAL-DEMO.md). Chay `START-LOCAL.cmd` de mo FE/BE voi dung cong va nap demo mot lan.

# WMS/RMA prototype

Prototype frontend độc lập cho tồn kho, fulfillment, hàng hoàn và QC.

## Chạy frontend

```powershell
cd frontend
npm install
npm run dev
```

Scope bản đầu: receipt/QC/put-away, inventory overview, reservation/pick/pack/handover và RMA nhận vật lý/QC/định đoạt. Frontend giữ lớp service để dùng API .NET qua cùng origin; fixture chỉ còn phục vụ trạng thái demo/fallback được ghi rõ trong UI.

Khi chạy backend trực tiếp ở máy phát triển, đặt `ASPNETCORE_ENVIRONMENT=Development` và dùng tài khoản demo `supervisor` / `WmsDemo!2026`. Xem [phân quyền người vận hành](docs/OPERATOR_ACCESS.md) để chọn quyền phù hợp và cấu hình tài khoản production. Chạy kiểm thử HTTP bằng `node tests/operator-access.mjs <đường-dẫn-DLL-WMS-net10>`.

## Chạy bằng container

Từ thư mục gốc, chạy `docker compose up --build`. Frontend ở `http://127.0.0.1:3214`, API ở `http://127.0.0.1:5118`, và SQLite nằm trong volume `wms-data`. Next.js chuyển `/api` vào backend nội bộ nên trình duyệt không cần biết hostname container.
