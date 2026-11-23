# WMS/RMA prototype

Prototype frontend độc lập cho tồn kho, fulfillment, hàng hoàn và QC.

## Chạy frontend

```powershell
cd frontend
npm install
npm run dev
```

Scope bản đầu: receipt/QC/put-away, inventory overview, reservation/pick/pack/handover và RMA nhận vật lý/QC/định đoạt. Dữ liệu hiện là mock; lớp service là điểm thay thế cho API .NET sau này.
