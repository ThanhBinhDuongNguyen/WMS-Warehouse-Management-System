export type StatusTone = "neutral" | "warning" | "success" | "danger" | "purple";
export type WorkStatus = "Scheduled" | "QC pending" | "Ready to put away" | "Put away" | "Reserved" | "Picking" | "Packed" | "Handed over" | "Awaiting receipt" | "Physically received" | "QC accepted" | "QC hold" | "Restocked" | "Disposed" | "Cancelled";

export interface WorkItem {
  id: string;
  apiId?: string;
  kind: "Receipt" | "Pick" | "RMA";
  reference: string;
  partner: string;
  status: WorkStatus;
  owner: string;
  updatedAt: string;
  completed?:boolean;
  createdBy?:string;
  receivedBy?:string;
  qcBy?:string;
  quantity: number | null;
  location: string;
  note: string;
  sku?: string;
  serial?: string;
  serialRequired?:boolean;
  serialScanCount?:number;
  serialIssue?:string;
  evidence?: string[];
  returnReason?: string;
  disposition?: "Restock" | "Repair" | "RTV" | "Dispose";
  scanVerified?: boolean;
  fromProcurement?: boolean;
  procurementSerialRequired?: boolean;
  procurementQcDelivery?: string;
  handoverRef?: string;
}

export interface StockRow { sku: string; product: string; location: string; onHand: number; reserved: number; quarantine: number; reorder: number; }
export interface AuditEvent { at: string; action: string; actor: string; detail: string; }
export interface StockMovement { id: string; at: string; sku: string; location: string; quantity: number; type: "Receipt" | "Delivery" | "RMA" | "Adjustment" | "Transfer" | "Count"; reference: string; reason?: string; }
export interface ReplenishmentRequest { id: string; sku: string; location: string; quantity: number; status: "Draft" | "Submitted" | "Closed" | "Cancelled"; requestedBy: string; createdAt: string; receiptWorkOrderId?: string; receiptCode?: string; }
