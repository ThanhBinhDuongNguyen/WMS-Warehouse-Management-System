import { http } from "@/services/http";
import type { AuditEvent, ReplenishmentRequest, StockMovement, StockRow, WorkItem, WorkStatus } from "@/features/wms/types/wms";

type ApiWork = { id: string; code: string; kind: "Receipt" | "Delivery" | "Rma"; status: string; partner: string; reference: string; owner: string; location: string; sku: string; quantity: number; serial?: string; note?: string; returnReason?: string; disposition?: "Restock" | "Repair" | "Rtv" | "Dispose"; scanVerified: boolean; updatedAt: string; fromProcurement?: boolean; procurementSerialRequired?: boolean; procurementQcDelivery?: string };
export type ProcurementQcInput = { countedQuantity: number; rejectedQuantity: number; acceptedSerials: string[] };
type ApiStock = { sku: string; product: string; location: string; onHand: number; reserved: number; quarantine: number; reorderLevel: number };
const kind = (value: ApiWork["kind"]): WorkItem["kind"] => value === "Delivery" ? "Pick" : value === "Rma" ? "RMA" : "Receipt";
const statuses: Record<string, WorkStatus> = { Scheduled: "Scheduled", QcPending: "QC pending", ReadyToPutAway: "Ready to put away", PutAway: "Put away", HandedOver: "Handed over", Reserved: "Reserved", Picking: "Picking", Packed: "Packed", AwaitingReceipt: "Awaiting receipt", PhysicallyReceived: "Physically received", QcAccepted: "QC accepted", QcHold: "QC hold", Restocked: "Restocked", Disposed: "Disposed", Cancelled: "Cancelled" };
const toWork = (item: ApiWork): WorkItem => ({ id: item.code, apiId: item.id, kind: kind(item.kind), reference: item.reference, partner: item.partner, status: statuses[item.status] ?? "Scheduled", owner: item.owner, updatedAt: new Date(item.updatedAt).toLocaleTimeString("vi-VN", { hour: "2-digit", minute: "2-digit" }), quantity: item.quantity, location: item.location, note: item.note ?? "", sku: item.sku, serial: item.serial, returnReason: item.returnReason, scanVerified: item.scanVerified, disposition: item.disposition === "Rtv" ? "RTV" : item.disposition,
  fromProcurement: item.fromProcurement, procurementSerialRequired: item.procurementSerialRequired, procurementQcDelivery: item.procurementQcDelivery });

export const wmsService = {
  dashboard: async () => {
    const [work, stock, audit, replenishment, ledger, policy] = await Promise.all([http.get<ApiWork[]>("/wms/work-orders"), http.get<ApiStock[]>("/wms/inventory"), http.get<{ createdAt: string; action: string; actor: string; detail: string }[]>("/wms/audit-events"), http.get<ReplenishmentRequest[]>("/wms/replenishments"), http.get<(Omit<StockMovement, "at" | "type"> & { createdAt: string; type: StockMovement["type"] | "Rma" })[]>("/wms/stock-movements"), http.get<{ safetyBuffer: number }>("/wms/policy")]);
    return { safetyBuffer: policy.data.safetyBuffer, workItems: work.data.map(toWork), stockRows: stock.data.map(row => ({ sku: row.sku, product: row.product, location: row.location, onHand: row.onHand, reserved: row.reserved, quarantine: row.quarantine, reorder: row.reorderLevel } satisfies StockRow)), auditEvents: audit.data.map(item => ({ at: new Date(item.createdAt).toLocaleTimeString("vi-VN", { hour: "2-digit", minute: "2-digit" }), action: item.action, actor: item.actor, detail: item.detail } satisfies AuditEvent)), replenishments: replenishment.data, movements: ledger.data.map(item => ({ ...item, type: item.type === "Rma" ? "RMA" : item.type, at: new Date(item.createdAt).toLocaleString("vi-VN") } satisfies StockMovement)) };
  },
  session: () => http.get<{ username: string; role: string }>("/wms/auth/me").then(response => response.data),
  createWorkOrder: (item: WorkItem) => http.post<ApiWork>("/wms/work-orders", { kind: item.kind === "Pick" ? "Delivery" : item.kind === "RMA" ? "Rma" : "Receipt", partner: item.partner, reference: item.reference, owner: item.owner, location: item.location, sku: item.sku, quantity: item.quantity, note: item.note }).then(response => toWork(response.data)),
  updateWorkOrder: (item: WorkItem) => http.put<ApiWork>(`/wms/work-orders/${item.apiId}`, { partner: item.partner, reference: item.reference, owner: item.owner, location: item.location, sku: item.sku, quantity: item.quantity, note: item.note, serial: item.serial, returnReason: item.returnReason }).then(response => toWork(response.data)),
  transition: (item: WorkItem, reason?: string, qc?: ProcurementQcInput) => http.post<ApiWork>(`/wms/work-orders/${item.apiId}/transition`, { status: Object.entries(statuses).find(([, value]) => value === item.status)?.[0], disposition: item.disposition === "RTV" ? "Rtv" : item.disposition, reason, ...qc }).then(response => toWork(response.data)),
  scan: (item: WorkItem, code = item.serial ?? "") => http.post<ApiWork>(`/wms/work-orders/${item.apiId}/scan`, { code }).then(response => toWork(response.data)),
  adjust: (sku: string, quantity: number, reason: string, location?: string) => http.post("/wms/inventory/adjustments", { sku, quantity, reason, location }),
  count: (sku: string, counted: number, reason: string, location?: string) => http.post("/wms/inventory/counts", { sku, counted, reason, location }),
  transfer: (sku: string, from: string, to: string, quantity: number) => http.post("/wms/inventory/transfers", { sku, from, to, quantity }),
  policy: (safetyBuffer: number, sku?: string, reorderLevel?: number, location?: string) => http.put("/wms/policy", { safetyBuffer, sku, reorderLevel, location }),
  createReplenishment: (sku: string, quantity: number, location?: string) => http.post("/wms/replenishments", { sku, quantity, location }),
  submitReplenishment: (id: string) => http.post(`/wms/replenishments/${id}/submit`),
  cancelReplenishment: (id: string) => http.post(`/wms/replenishments/${id}/cancel`),
};
