using NexusOms.WmsRma.Api.Domain;

namespace NexusOms.WmsRma.Api.Contracts;

public record CreateWorkOrderRequest(WorkKind Kind, string Partner, string Reference, string Owner, string Location, string Sku, int Quantity, string? Note);
public record UpdateWorkOrderRequest(string Partner, string Reference, string Owner, string Location, string Sku, int Quantity, string? Note, string? Serial, string? ReturnReason);
public record TransitionRequest(WorkStatus Status, RmaDisposition? Disposition = null, string? Reason = null);
public record ScanRequest(string Code);
public record AdjustmentRequest(string Sku, int Quantity, string Reason);
public record TransferRequest(string Sku, string From, string To, int Quantity);
public record CountRequest(string Sku, int Counted, string Reason);
public record PolicyRequest(int SafetyBuffer, string? Sku, int? ReorderLevel);
public record CreateReplenishmentRequest(string Sku, int Quantity);
public record ReplenishmentResponse(Guid Id, string Sku, string Location, int Quantity, ReplenishmentStatus Status, string RequestedBy, DateTimeOffset CreatedAt, Guid? ReceiptWorkOrderId, string? ReceiptCode);
public record WorkOrderResponse(Guid Id, string Code, WorkKind Kind, WorkStatus Status, string Partner, string Reference, string Owner, string Location, string Sku, int Quantity, string? Serial, string? Note, string? ReturnReason, RmaDisposition? Disposition, bool ScanVerified, DateTimeOffset UpdatedAt);
public record InventoryResponse(string Sku, string Product, string Location, int OnHand, int Reserved, int Quarantine, int Atp, int ReorderLevel);
