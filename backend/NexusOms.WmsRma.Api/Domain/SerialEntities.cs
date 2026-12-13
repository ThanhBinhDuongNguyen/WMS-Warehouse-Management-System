namespace NexusOms.WmsRma.Api.Domain;
public sealed class SerialStock : IWarehouseRecord
{
    public required string SerialKey { get; set; }
    public string WarehouseId { get; set; }="WH-DEMO";
    public required string Sku { get; set; }
    public required string Location { get; set; }
    public required string State { get; set; }
    public Guid? ActiveWorkOrderId { get; set; }
    public Guid? ReceiptWorkOrderId { get; set; }
    public Guid? LastDeliveryWorkOrderId { get; set; }
    public string? LastDeliveryReference { get; set; }
    public int Version { get; set; }=1;
}
public sealed class SerialTrace : IWarehouseRecord
{
    public Guid Id { get; set; }=Guid.NewGuid();
    public string WarehouseId { get; set; }="WH-DEMO";
    public required string SerialKey { get; set; }
    public Guid? WorkOrderId { get; set; }
    public required string Reference { get; set; }
    public required string Action { get; set; }
    public required string Actor { get; set; }
    public required string Detail { get; set; }
    public DateTimeOffset At { get; set; }=DateTimeOffset.UtcNow;
}
