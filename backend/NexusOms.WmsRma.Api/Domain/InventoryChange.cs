namespace NexusOms.WmsRma.Api.Domain;

public sealed class InventoryChange : IWarehouseRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string WarehouseId { get; set; } = "WH-DEMO";
    public Guid RequestId { get; set; }
    public required string PayloadHash { get; set; }
    public required string Sku { get; set; }
    public required string Location { get; set; }
    public required string Kind { get; set; }
    public int Amount { get; set; }
    public int ExpectedOnHand { get; set; }
    public required string Reason { get; set; }
    public required string ProposedBy { get; set; }
    public string Status { get; set; } = "PendingApproval";
    public int Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? ReviewedBy { get; set; }
    public string? ReviewReason { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? EvidenceFileName { get; set; }
    public string? EvidenceContentType { get; set; }
    public string? EvidenceSha256 { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public byte[]? EvidenceContent { get; set; }
    public Guid? MovementId { get; set; }
    public Guid? CorrectionOfMovementId { get; set; }
}
