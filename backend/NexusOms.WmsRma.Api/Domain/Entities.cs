namespace NexusOms.WmsRma.Api.Domain;

public class WorkOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Code { get; set; }
    public WorkKind Kind { get; set; }
    public WorkStatus Status { get; set; }
    public required string Partner { get; set; }
    public required string Reference { get; set; }
    public required string Owner { get; set; }
    public required string Location { get; set; }
    public required string Sku { get; set; }
    public int Quantity { get; set; }
    public string? Serial { get; set; }
    public string? Note { get; set; }
    public string? ReturnReason { get; set; }
    public RmaDisposition? Disposition { get; set; }
    public bool ScanVerified { get; set; }
    public bool StockPosted { get; set; }
    public WorkStockHold StockHold { get; set; }
    public Guid? ReplenishmentRequestId { get; set; }
    public Guid? ProcurementPlanId { get; set; }
    public Guid? ProcurementParentWorkOrderId { get; set; }
    public string? ProcurementLineId { get; set; }
    public int? ProcurementExpectedQuantity { get; set; }
    public bool ProcurementSerialRequired { get; set; }
    public string? ProcurementQcDelivery { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class ProcurementReceiptPlan
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string LegalEntityId { get; set; }
    public required string WarehouseId { get; set; }
    public required string PurchaseOrderId { get; set; }
    public int PurchaseOrderVersion { get; set; }
    public required string PayloadHash { get; set; }
    public required string CorrelationId { get; set; }
}

public class ProcurementPlanChange
{
    public Guid Id { get; set; }
    public Guid PlanId { get; set; }
    public required string PayloadHash { get; set; }
    public required string Status { get; set; }
    public string? Reason { get; set; }
}

public class ProcurementQcOutbox
{
    public Guid WorkOrderId { get; set; }
    public required string MessageId { get; set; }
    public required string CorrelationId { get; set; }
    public required string IdempotencyKey { get; set; }
    public required string PayloadJson { get; set; }
    public int Attempts { get; set; }
    public long NextAttemptTicks { get; set; }
    public long LeaseUntilTicks { get; set; }
    public string Status { get; set; } = "Pending";
    public string? LastError { get; set; }
}

public class OmsRelease
{
    public required string Id { get; set; }
    public required string PayloadHash { get; set; }
    public ICollection<OmsReleaseLine> Lines { get; set; } = [];
}

public class OmsReleaseLine
{
    public required string ReleaseId { get; set; }
    public required string DemandLineId { get; set; }
    public Guid WorkOrderId { get; set; }
    public WorkOrder WorkOrder { get; set; } = null!;
}

public class InventoryBalance
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Sku { get; set; }
    public required string Product { get; set; }
    public required string Location { get; set; }
    public int OnHand { get; set; }
    public int Reserved { get; set; }
    public int Quarantine { get; set; }
    public int ReorderLevel { get; set; }
}

public class StockMovement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Sku { get; set; }
    public required string Location { get; set; }
    public int Quantity { get; set; }
    public StockMovementType Type { get; set; }
    public required string Reference { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class AuditEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Action { get; set; }
    public required string Actor { get; set; }
    public required string Detail { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class WarehousePolicy
{
    public int Id { get; set; } = 1;
    public int SafetyBuffer { get; set; } = 2;
}

public class ReplenishmentRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Sku { get; set; }
    public required string Location { get; set; }
    public int Quantity { get; set; }
    public ReplenishmentStatus Status { get; set; } = ReplenishmentStatus.Draft;
    public required string RequestedBy { get; set; }
    public Guid? ReceiptWorkOrderId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
