using NexusOms.WmsRma.Api.Domain;

namespace NexusOms.WmsRma.Api.Contracts;

public record CreateWorkOrderRequest(WorkKind Kind, string Partner, string Reference, string Owner, string Location, string Sku, int Quantity, string? Note, string? Serial = null, string? ReturnReason = null, bool SerialRequired = false);
public record UpdateWorkOrderRequest(string Partner, string Reference, string Owner, string Location, string Sku, int? Quantity, string? Note, string? Serial, string? ReturnReason);
public record TransitionRequest(WorkStatus Status, RmaDisposition? Disposition = null, string? Reason = null,
    int? CountedQuantity = null, int? RejectedQuantity = null, string[]? AcceptedSerials = null);
public record ScanRequest(string Code, string? Location = null);
public record AdjustmentRequest(string Sku, int Quantity, string Reason, string? Location = null, Guid RequestId = default, string? EvidenceFileName = null, string? EvidenceBase64 = null);
public record TransferRequest(string Sku, string From, string To, int Quantity, string[]? Serials = null);
public record CountRequest(string Sku, int Counted, string Reason, string? Location = null, Guid RequestId = default, string? EvidenceFileName = null, string? EvidenceBase64 = null);
public record PolicyRequest(int SafetyBuffer, string? Sku, int? ReorderLevel, string? Location = null, int? ReceiptCountTolerance = null);
public record CreateReplenishmentRequest(string Sku, int Quantity, string? Location = null);
public record ReplenishmentPlanRequest(string Sku, string Location, decimal? AverageDailyDemand, int LeadDays,
    int SafetyStock, int ConfirmedIncoming, int CoverageDays, int MinimumOrder, int PackSize);
public record ReplenishmentPlan(int OnHand, int Reserved, int Quarantine, int LeadDemand, int ConfirmedIncoming,
    int InventoryPosition, int ReorderPoint, int TargetPosition, int SuggestedQuantity);
public record ReplenishmentResponse(Guid Id, string Sku, string Location, int Quantity, ReplenishmentStatus Status, string RequestedBy, DateTimeOffset CreatedAt, Guid? ReceiptWorkOrderId, string? ReceiptCode);
public record WorkOrderResponse(Guid Id, string Code, WorkKind Kind, WorkStatus Status, string Partner, string Reference, string Owner, string Location, string Sku, int? Quantity, string? Serial, string? Note, string? ReturnReason, RmaDisposition? Disposition, bool ScanVerified, DateTimeOffset UpdatedAt,
    bool FromProcurement = false, bool ProcurementSerialRequired = false, string? ProcurementQcDelivery = null, bool SerialRequired = false, int SerialScanCount = 0, string? SerialIssue = null, bool Completed = false, string? CreatedBy = null, string? ReceivedBy = null, string? QcBy = null);
public record InventoryResponse(string Sku, string Product, string Location, int OnHand, int Reserved, int Quarantine, int Atp, int ReorderLevel);
public record OmsReleaseCommand(string WarehouseId, string ReleaseId, int ReleaseVersion, string DemandId, OmsReleaseItem[] Lines);
public record OmsReleaseItem(string DemandLineId, string SkuId, string Location, int Qty);
public record OmsReleaseResult(string ReleaseId, IReadOnlyList<OmsReleaseLineResult> Lines);
public record OmsReleaseLineResult(string DemandLineId, Guid WorkOrderId, string Code, WorkStatus Status);
