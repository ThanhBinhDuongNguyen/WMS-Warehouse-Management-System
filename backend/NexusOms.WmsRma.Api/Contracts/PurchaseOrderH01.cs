using System.Text.Json.Serialization;

namespace NexusOms.WmsRma.Api.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PurchaseOrderEnvelope(string MessageId, string ContractId, int SchemaVersion, string Kind,
    string Source, string Target, string LegalEntityId, string CorrelationId, string OccurredAt,
    string RecordedAt, string IdempotencyKey, PurchaseOrderData Data);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PurchaseOrderData(string PoId, int PoVersion, string LegalEntityId, string VendorId,
    string WarehouseId, PurchaseOrderItem[] Lines);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PurchaseOrderItem(string PoLineId, string SkuId, string Uom, string Qty, bool SerialRequired);
