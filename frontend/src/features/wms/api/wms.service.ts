import {accessCan} from "@/access/AccessShell";
import { http } from "@/services/http";
import type { AuditEvent, ReplenishmentRequest, StockMovement, StockRow, WorkItem, WorkStatus } from "@/features/wms/types/wms";

type ApiWork = { createdBy?:string; receivedBy?:string; qcBy?:string; completed?:boolean; id: string; code: string; kind: "Receipt" | "Delivery" | "Rma"; status: string; partner: string; reference: string; owner: string; location: string; sku: string; quantity: number | null; serial?: string; serialRequired?:boolean; serialScanCount?:number; serialIssue?:string; note?: string; returnReason?: string; disposition?: "Restock" | "Repair" | "Rtv" | "Dispose"; scanVerified: boolean; updatedAt: string; fromProcurement?: boolean; procurementSerialRequired?: boolean; procurementQcDelivery?: string };
export type ProcurementQcInput = { countedQuantity: number; rejectedQuantity: number; acceptedSerials: string[] };
type ApiStock = { sku: string; product: string; location: string; onHand: number; reserved: number; quarantine: number; reorderLevel: number };
const kind = (value: ApiWork["kind"]): WorkItem["kind"] => value === "Delivery" ? "Pick" : value === "Rma" ? "RMA" : "Receipt";
const statuses: Record<string, WorkStatus> = { Scheduled: "Scheduled", QcPending: "QC pending", ReadyToPutAway: "Ready to put away", PutAway: "Put away", HandedOver: "Handed over", Reserved: "Reserved", Picking: "Picking", Packed: "Packed", AwaitingReceipt: "Awaiting receipt", PhysicallyReceived: "Physically received", QcAccepted: "QC accepted", QcHold: "QC hold", Restocked: "Restocked", Disposed: "Disposed", Cancelled: "Cancelled" };
const toWork = (item: ApiWork): WorkItem => ({ createdBy:item.createdBy,receivedBy:item.receivedBy,qcBy:item.qcBy,completed:item.completed, id: item.code, apiId: item.id, kind: kind(item.kind), reference: item.reference, partner: item.partner, status: statuses[item.status] ?? "Scheduled", owner: item.owner, updatedAt: new Date(item.updatedAt).toLocaleTimeString("vi-VN", { hour: "2-digit", minute: "2-digit" }), quantity: item.quantity, location: item.location, note: item.note ?? "", sku: item.sku, serial: item.serial, serialRequired:item.serialRequired,serialScanCount:item.serialScanCount,serialIssue:item.serialIssue, returnReason: item.returnReason, scanVerified: item.scanVerified, disposition: item.disposition === "Rtv" ? "RTV" : item.disposition,
  fromProcurement: item.fromProcurement, procurementSerialRequired: item.procurementSerialRequired, procurementQcDelivery: item.procurementQcDelivery });

export type WorkEvidence = { id: string; fileName: string; contentType: string; size: number; sha256: string; uploadedBy: string; createdAt: string };
export type WorkHistory = { id: string; action: string; actor: string; detail: string; createdAt: string };

export const wmsService = {
  readWorkOrder: (id: string) => http.get<ApiWork>(`/wms/work-orders/${id}`).then(response => toWork(response.data)),
  history: (id: string) => http.get<WorkHistory[]>(`/wms/work-orders/${id}/history`).then(response => response.data),
  evidence: (id: string) => http.get<WorkEvidence[]>(`/wms/work-orders/${id}/evidence`).then(response => response.data),
  uploadEvidence: async (id: string, file: File) => {
    const form = new FormData(); form.append("file", file);
    return http.post<WorkEvidence>(`/wms/work-orders/${id}/evidence`, form, { headers: { "Content-Type": undefined } }).then(response => response.data);
  },
  downloadEvidence: (workId: string, id: string) => http.get<Blob>(`/wms/work-orders/${workId}/evidence/${id}`, { responseType: "blob" }).then(response => response.data),
  dashboard: async () => {
    const [work, stock, audit, replenishment, ledger, policy] = await Promise.all([(accessCan("receipts")||accessCan("deliveries")||accessCan("rma"))?http.get<ApiWork[]>("/wms/work-orders"):Promise.resolve({data:[] as ApiWork[]}), accessCan("inventory")?http.get<ApiStock[]>("/wms/inventory"):Promise.resolve({data:[] as ApiStock[]}), accessCan("reports")?http.get<{ createdAt: string; action: string; actor: string; detail: string }[]>("/wms/audit-events"):Promise.resolve({data:[]}), accessCan("inventory")?http.get<ReplenishmentRequest[]>("/wms/replenishments"):Promise.resolve({data:[] as ReplenishmentRequest[]}), accessCan("inventory")?http.get<(Omit<StockMovement, "at" | "type"> & { createdAt: string; type: StockMovement["type"] | "Rma" })[]>("/wms/stock-movements"):Promise.resolve({data:[]}), http.get<{ safetyBuffer: number }>("/wms/policy")]);
    return { safetyBuffer: policy.data.safetyBuffer, workItems: work.data.map(toWork), stockRows: stock.data.map(row => ({ sku: row.sku, product: row.product, location: row.location, onHand: row.onHand, reserved: row.reserved, quarantine: row.quarantine, reorder: row.reorderLevel } satisfies StockRow)), auditEvents: audit.data.map(item => ({ at: new Date(item.createdAt).toLocaleTimeString("vi-VN", { hour: "2-digit", minute: "2-digit" }), action: item.action, actor: item.actor, detail: item.detail } satisfies AuditEvent)), replenishments: replenishment.data, movements: ledger.data.map(item => ({ ...item, type: item.type === "Rma" ? "RMA" : item.type, at: new Date(item.createdAt).toLocaleString("vi-VN") } satisfies StockMovement)) };
  },
  session: () => http.get<{ username: string; role: string }>("/wms/auth/me").then(response => response.data),
  createWorkOrder: (item: WorkItem) => http.post<ApiWork>("/wms/work-orders", { kind: item.kind === "Pick" ? "Delivery" : item.kind === "RMA" ? "Rma" : "Receipt", partner: item.partner, reference: item.reference, owner: item.owner, location: item.location, sku: item.sku, quantity: item.quantity, note: item.note, serial: item.serial, serialRequired:item.serialRequired,serialScanCount:item.serialScanCount,serialIssue:item.serialIssue, returnReason: item.returnReason }).then(response => toWork(response.data)),
  updateWorkOrder: (item: WorkItem) => http.put<ApiWork>(`/wms/work-orders/${item.apiId}`, { partner: item.partner, reference: item.reference, owner: item.owner, location: item.location, sku: item.sku, quantity: item.quantity, note: item.note, serial: item.serial, serialRequired:item.serialRequired,serialScanCount:item.serialScanCount,serialIssue:item.serialIssue, returnReason: item.returnReason }).then(response => toWork(response.data)),
  transition: (item: WorkItem, reason?: string, qc?: ProcurementQcInput) => http.post<ApiWork>(`/wms/work-orders/${item.apiId}/transition`, { status: Object.entries(statuses).find(([, value]) => value === item.status)?.[0], disposition: item.disposition === "RTV" ? "Rtv" : item.disposition, reason, ...qc }).then(response => toWork(response.data)),
  scan: (item: WorkItem, code = item.serial ?? "", location?:string) => http.post<ApiWork>(`/wms/work-orders/${item.apiId}/scan`, { code, location }).then(response => toWork(response.data)),
  adjust: (sku: string, quantity: number, reason: string, location?: string) => http.post("/wms/inventory/adjustments", { sku, quantity, reason, location, requestId: crypto.randomUUID() }),
  count: (sku: string, counted: number, reason: string, location?: string) => http.post("/wms/inventory/counts", { sku, counted, reason, location, requestId: crypto.randomUUID() }),
  transfer: (sku: string, from: string, to: string, quantity: number, serials?:string[]) => http.post("/wms/inventory/transfers", { sku, from, to, quantity, serials }),
  readPolicy: () => http.get<{ safetyBuffer: number; receiptCountTolerance: number }>("/wms/policy").then(r => r.data),
  policy: (safetyBuffer: number, sku?: string, reorderLevel?: number, location?: string, receiptCountTolerance?: number) => http.put("/wms/policy", { safetyBuffer, sku, reorderLevel, location, receiptCountTolerance }),
  createReplenishment: (sku: string, quantity: number, location?: string) => http.post("/wms/replenishments", { sku, quantity, location }),
  submitReplenishment: (id: string) => http.post(`/wms/replenishments/${id}/submit`),
  cancelReplenishment: (id: string) => http.post(`/wms/replenishments/${id}/cancel`),
};
