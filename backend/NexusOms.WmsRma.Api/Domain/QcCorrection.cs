namespace NexusOms.WmsRma.Api.Domain;
public sealed class QcCorrection : IWarehouseRecord
{
    public Guid Id { get; set; }=Guid.NewGuid();
    public string WarehouseId { get; set; }="WH-DEMO";
    public Guid WorkOrderId { get; set; }
    public Guid RequestId { get; set; }
    public required string PayloadHash { get; set; }
    public DateTimeOffset ExpectedUpdatedAt { get; set; }
    public WorkStatus PreviousStatus { get; set; }
    public required string PreviousQcBy { get; set; }
    public WorkStatus NewStatus { get; set; }
    public Guid EvidenceId { get; set; }
    public required string Reason { get; set; }
    public required string ProposedBy { get; set; }
    public string Status { get; set; }="PendingApproval";
    public int Version { get; set; }=1;
    public DateTimeOffset CreatedAt { get; set; }=DateTimeOffset.UtcNow;
    public string? ReviewedBy { get; set; }
    public string? ReviewReason { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
}
