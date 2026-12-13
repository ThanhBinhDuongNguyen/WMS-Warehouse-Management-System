using System.Text.Json;
using System.Text.Json.Serialization;
namespace NexusOms.WmsRma.Api.Contracts;
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RefundData(string RefundId,string OrderId,string OrderLineId,string ShopId,JsonElement AmountMinor,string Currency,string Status,string Authority,string Channel,string? SourceRefundId=null,string? RmaId=null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RefundEnvelope(string MessageId,string ContractId,int SchemaVersion,string Kind,string Source,string Target,string LegalEntityId,string CorrelationId,string OccurredAt,string RecordedAt,string IdempotencyKey,RefundData Data);
public sealed record ManualRefundInput(string LegalEntityId,DateTimeOffset OccurredAt,Guid RequestId,RefundData Data,string? EvidenceFileName,string? EvidenceBase64);
public sealed record RmaIdentityInput(DateTimeOffset ExpectedUpdatedAt,string LegalEntityId,string ShopId,string Channel,string OrderLineId,string Currency,Guid EvidenceId,string? ExternalRmaId=null);
public sealed record HandoffInput(DateTimeOffset ExpectedUpdatedAt,string RequestKey,string Reason,Guid[] EvidenceIds,Guid? CorrectionOfId=null);
public sealed record CloseRmaInput(DateTimeOffset ExpectedUpdatedAt,string Reason,Guid RequestId,Guid? OutcomeId=null,int? ExpectedOutcomeVersion=null,Guid? ExceptionEvidenceId=null,string? ExceptionAuthority=null,string? ExceptionReference=null);
