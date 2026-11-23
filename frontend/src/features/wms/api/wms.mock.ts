import type { AuditEvent, StockRow, WorkItem } from "@/features/wms/types/wms";

export const workItems: WorkItem[] = [
  { id: "IN/00048", kind: "Receipt", reference: "PO-2026-0118", partner: "Công ty An Phú", status: "QC pending", owner: "Mai Anh", updatedAt: "09:20", quantity: 48, location: "Dock D-02", note: "2 kiện chờ kiểm seal" },
  { id: "IN/00049", kind: "Receipt", reference: "PO-2026-0120", partner: "Lumi Home", status: "Scheduled", owner: "Quang Minh", updatedAt: "08:45", quantity: 120, location: "Dock D-01", note: "ASN đã xác nhận" },
  { id: "PICK/00412", kind: "Pick", reference: "SO-2026-0841", partner: "TikTok Shop", status: "Picking", owner: "Đức Long", updatedAt: "09:12", quantity: 6, location: "A-01-02", note: "Hạn bàn giao 11:00" },
  { id: "PICK/00413", kind: "Pick", reference: "SO-2026-0842", partner: "Shopee", status: "Reserved", owner: "Chưa gán", updatedAt: "09:05", quantity: 3, location: "B-03-01", note: "Ưu tiên SLA" },
  { id: "RMA-018", kind: "RMA", reference: "SO-2026-0792", partner: "TikTok Shop", status: "QC hold", owner: "Hà My", updatedAt: "09:20", quantity: 1, location: "Return-QA", note: "Sai serial, chờ duyệt xử lý" },
  { id: "RMA-019", kind: "RMA", reference: "SO-2026-0786", partner: "Shopee", status: "Awaiting receipt", owner: "Chưa gán", updatedAt: "08:55", quantity: 2, location: "Return dock", note: "Có ảnh nguồn và vận đơn" },
  { id: "RMA-020", kind: "RMA", reference: "SO-2026-0761", partner: "D2C", status: "Restocked", owner: "Hà My", updatedAt: "Hôm qua", quantity: 1, location: "A-02-04", note: "QC đạt, đã nhập lại" },
];

export const stockRows: StockRow[] = [
  { sku: "NXS-EAR-001", product: "Tai nghe Nexus Air", location: "A-01-02", onHand: 124, reserved: 6, quarantine: 2, reorder: 40 },
  { sku: "NXS-HOM-014", product: "Đèn bàn Lumi", location: "B-03-01", onHand: 36, reserved: 3, quarantine: 0, reorder: 30 },
  { sku: "NXS-CBL-008", product: "Cáp USB-C 1m", location: "A-02-04", onHand: 240, reserved: 12, quarantine: 0, reorder: 80 },
  { sku: "NXS-EAR-002", product: "Tai nghe Nexus Pro", location: "Q-01-01", onHand: 18, reserved: 0, quarantine: 5, reorder: 25 },
];

export const auditEvents: AuditEvent[] = [
  { at: "09:20", action: "QC hold", actor: "Hà My", detail: "RMA-018: serial thực tế không khớp chứng từ." },
  { at: "09:12", action: "Pick started", actor: "Đức Long", detail: "PICK/00412 được nhận xử lý tại A-01-02." },
  { at: "09:05", action: "Reservation created", actor: "OMS adapter", detail: "PICK/00413 giữ chỗ 3 đơn vị." },
  { at: "08:45", action: "Receipt scheduled", actor: "Quang Minh", detail: "IN/00049 được đặt lịch tại Dock D-01." },
];
