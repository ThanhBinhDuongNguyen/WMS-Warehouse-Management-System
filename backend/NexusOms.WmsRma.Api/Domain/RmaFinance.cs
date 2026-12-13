namespace NexusOms.WmsRma.Api.Domain;
public sealed class RefundOutcome : IWarehouseRecord
{
 public Guid Id{get;set;}=Guid.NewGuid();public string WarehouseId{get;set;}="WH-DEMO";public required string LegalEntityId{get;set;}public required string Channel{get;set;}public required string ShopId{get;set;}public required string Authority{get;set;}public required string ExternalRefundId{get;set;}public required string RefundId{get;set;}public required string OrderId{get;set;}public required string OrderLineId{get;set;}public string? ExternalRmaId{get;set;}public required string Currency{get;set;}public long AmountMinor{get;set;}public string Status{get;set;}="PENDING";public DateTimeOffset OccurredAt{get;set;}public DateTimeOffset RecordedAt{get;set;}public Guid CurrentEventId{get;set;}public string Origin{get;set;}="H12";public required string RecordedBy{get;set;}public Guid? BoundWorkOrderId{get;set;}public int Version{get;set;}=1;
}
public sealed class RefundOutcomeEvent : IWarehouseRecord
{
 public Guid Id{get;set;}=Guid.NewGuid();public string WarehouseId{get;set;}="WH-DEMO";public Guid OutcomeId{get;set;}public required string CarrierSource{get;set;}public required string MessageId{get;set;}public required string IdempotencyKey{get;set;}public required string PayloadHash{get;set;}public required string Origin{get;set;}public required string RecordedBy{get;set;}public required string Status{get;set;}public long AmountMinor{get;set;}public DateTimeOffset OccurredAt{get;set;}public DateTimeOffset RecordedAt{get;set;}public DateTimeOffset ReceivedAt{get;set;}=DateTimeOffset.UtcNow;public required string ResultJson{get;set;}[System.Text.Json.Serialization.JsonIgnore]public string RawJson{get;set;}="";public string? EvidenceName{get;set;}public string? EvidenceType{get;set;}public string? EvidenceHash{get;set;}[System.Text.Json.Serialization.JsonIgnore]public byte[]? EvidenceContent{get;set;}
}
public sealed class RmaHandoff : IWarehouseRecord
{
 public Guid Id{get;set;}=Guid.NewGuid();public string WarehouseId{get;set;}="WH-DEMO";public Guid WorkOrderId{get;set;}public required string RequestKey{get;set;}public required string RootRequestKey{get;set;}public required string PayloadHash{get;set;}public required string SnapshotHash{get;set;}public int Version{get;set;}public Guid? CorrectionOfId{get;set;}public required string Processor{get;set;}public required string Reason{get;set;}public required string CreatedBy{get;set;}public DateTimeOffset CreatedAt{get;set;}=DateTimeOffset.UtcNow;public required string ProofIdsJson{get;set;}[System.Text.Json.Serialization.JsonIgnore]public string ManifestJson{get;set;}="";
}
public sealed class RmaClosure : IWarehouseRecord
{
 public Guid Id{get;set;}=Guid.NewGuid();public string WarehouseId{get;set;}="WH-DEMO";public Guid WorkOrderId{get;set;}public Guid? RequestId{get;set;}public string? PayloadHash{get;set;}public string Kind{get;set;}="Closed";public Guid? PreviousClosureId{get;set;}public Guid? OutcomeId{get;set;}public Guid? OutcomeEventId{get;set;}public long? OutcomeAmountMinor{get;set;}public Guid? ExceptionEvidenceId{get;set;}public string? ExceptionAuthority{get;set;}public string? ExceptionReference{get;set;}public required string Reason{get;set;}public required string Actor{get;set;}public DateTimeOffset CreatedAt{get;set;}=DateTimeOffset.UtcNow;
}
