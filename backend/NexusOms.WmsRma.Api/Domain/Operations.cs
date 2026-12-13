namespace NexusOms.WmsRma.Api.Domain;
public sealed class WmsCatalogItem : IWarehouseRecord
{
 public string WarehouseId{get;set;}="WH-DEMO"; public required string Sku{get;set;} public required string Product{get;set;} public string Uom{get;set;}="EA";public bool SerialRequired{get;set;} public int Version{get;set;}=1;
}
public sealed class SourceAuthority : IWarehouseRecord
{
 public string WarehouseId{get;set;}="WH-DEMO";public required string Dataset{get;set;}public string Mode{get;set;}="Local";public bool Frozen{get;set;}public int Version{get;set;}=1;public int MappingVersion{get;set;}=1;public long Sequence{get;set;}public string Checkpoint{get;set;}="";
}
public sealed class SourceBinding : IWarehouseRecord
{
 public Guid Id{get;set;}=Guid.NewGuid();public string WarehouseId{get;set;}="WH-DEMO";public required string Dataset{get;set;}public required string Source{get;set;}public required string ExternalId{get;set;}public Guid WorkOrderId{get;set;}public string? PayloadHash{get;set;}public Guid? SourceChangeId{get;set;}
}
public sealed class SourceChange : IWarehouseRecord
{
 public Guid Id{get;set;}=Guid.NewGuid();public string WarehouseId{get;set;}="WH-DEMO";public required string Dataset{get;set;}public required string TargetMode{get;set;}public Guid RequestId{get;set;}public required string PayloadHash{get;set;}public required string Reason{get;set;}public required string ProposedBy{get;set;}public string Status{get;set;}="Frozen";public int Version{get;set;}=1;public int AuthorityVersion{get;set;}public long Sequence{get;set;}public string SnapshotJson{get;set;}="{}";public string MappingJson{get;set;}="[]";public required string Checkpoint{get;set;}public required string EvidenceName{get;set;}public required string EvidenceType{get;set;}public required string EvidenceHash{get;set;}[System.Text.Json.Serialization.JsonIgnore]public required byte[] EvidenceContent{get;set;}public string? ReviewedBy{get;set;}public string? ReviewReason{get;set;}public DateTimeOffset CreatedAt{get;set;}=DateTimeOffset.UtcNow;public DateTimeOffset? ActivatedAt{get;set;}
}
public sealed class WmsImportBatch : IWarehouseRecord
{
 public Guid Id{get;set;}=Guid.NewGuid();public string WarehouseId{get;set;}="WH-DEMO";public required string Dataset{get;set;}public required string FileName{get;set;}public required string Checksum{get;set;}[System.Text.Json.Serialization.JsonIgnore]public required byte[] RawContent{get;set;}public string RowsJson{get;set;}="[]";public string Status{get;set;}="Previewed";public int Version{get;set;}=1;public int MappingVersion{get;set;}=1;public required string CreatedBy{get;set;}public DateTimeOffset CreatedAt{get;set;}=DateTimeOffset.UtcNow;public DateTimeOffset? CommittedAt{get;set;}
}
public sealed class WmsCase : IWarehouseRecord
{
 public Guid Id{get;set;}=Guid.NewGuid();public string WarehouseId{get;set;}="WH-DEMO";public Guid RequestId{get;set;}public required string PayloadHash{get;set;}public Guid? WorkOrderId{get;set;}public required string Title{get;set;}public required string Reason{get;set;}public required string Owner{get;set;}public required string CreatedBy{get;set;}public DateTimeOffset DueAt{get;set;}public string Status{get;set;}="Open";public int Version{get;set;}=1;public DateTimeOffset CreatedAt{get;set;}=DateTimeOffset.UtcNow;
}
public sealed class WmsCaseActivity : IWarehouseRecord
{
 public Guid Id{get;set;}=Guid.NewGuid();public string WarehouseId{get;set;}="WH-DEMO";public Guid CaseId{get;set;}public Guid? RequestId{get;set;}public string? PayloadHash{get;set;}public required string Action{get;set;}public required string Actor{get;set;}public required string Note{get;set;}public string? Outcome{get;set;}public string? EvidenceName{get;set;}public string? EvidenceType{get;set;}public string? EvidenceHash{get;set;}[System.Text.Json.Serialization.JsonIgnore]public byte[]? EvidenceContent{get;set;}public DateTimeOffset CreatedAt{get;set;}=DateTimeOffset.UtcNow;
}
