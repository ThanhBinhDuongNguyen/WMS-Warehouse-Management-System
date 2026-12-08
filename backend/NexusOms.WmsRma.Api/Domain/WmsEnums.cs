namespace NexusOms.WmsRma.Api.Domain;

public enum WorkKind { Receipt, Delivery, Rma }
public enum WorkStatus { Scheduled, QcPending, ReadyToPutAway, Reserved, Picking, Packed, AwaitingReceipt, PhysicallyReceived, QcAccepted, QcHold, Restocked, Disposed, Cancelled, PutAway, HandedOver }
public enum WorkStockHold { None, Reserved, Quarantined }
public enum StockMovementType { Receipt, Delivery, Rma, Adjustment, Transfer, Count }
public enum RmaDisposition { Restock, Repair, Rtv, Dispose }
public enum ReplenishmentStatus { Draft, Submitted, Closed, Cancelled }
