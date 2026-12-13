namespace NexusOms.WmsRma.Api.Domain;
public sealed class ReceiptInspection : IWarehouseRecord
{
    public Guid WorkOrderId { get; set; }
    public WorkOrder WorkOrder { get; set; } = null!;
    public string WarehouseId { get; set; } = "WH-DEMO";
    public bool PhysicalReceived { get; set; }
    public int ExpectedQuantity { get; set; }
    public int Tolerance { get; set; }
    public int FirstCount { get; set; }
    public required string FirstBy { get; set; }
    public Guid FirstRequestId { get; set; }
    public required string FirstHash { get; set; }
    public bool FirstSealIntact { get; set; }
    public required string FirstReason { get; set; }
    public Guid? FirstEvidenceId { get; set; }
    public DateTimeOffset FirstAt { get; set; } = DateTimeOffset.UtcNow;
    public int? SecondCount { get; set; }
    public string? SecondBy { get; set; }
    public Guid? SecondRequestId { get; set; }
    public string? SecondHash { get; set; }
    public bool? SecondSealIntact { get; set; }
    public string? SecondReason { get; set; }
    public Guid? SecondEvidenceId { get; set; }
    public DateTimeOffset? SecondAt { get; set; }
    public string? HoldResolvedBy { get; set; }
    public string? HoldResolution { get; set; }
    public Guid? HoldEvidenceId { get; set; }
    public int? RejectedQuantity { get; set; }
    public string? RejectedDisposition { get; set; }
    public string? RejectedDisposedBy { get; set; }
    public string? RejectedReason { get; set; }
    public Guid? RejectedEvidenceId { get; set; }
    public DateTimeOffset? RejectedDisposedAt { get; set; }
    public int Version { get; set; } = 1;
}
