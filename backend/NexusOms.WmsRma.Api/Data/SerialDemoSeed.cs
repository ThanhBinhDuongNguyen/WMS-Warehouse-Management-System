using System.Text;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Domain;
namespace NexusOms.WmsRma.Api.Data;
public static class SerialDemoSeed
{
 public static async Task InitializeAsync(WmsDbContext db)
 {
  const string marker="serial-demo-v1",sku="DEMO-SERIAL-001",location="SERIAL-A";
  if(await db.AuditEvents.IgnoreQueryFilters().AnyAsync(x=>x.Actor==marker)||await db.SerialStocks.IgnoreQueryFilters().AnyAsync(x=>x.SerialKey.StartsWith("DEMO-SN-"))||await db.InventoryBalances.IgnoreQueryFilters().AnyAsync(x=>x.Sku==sku))return;
  var at=new DateTimeOffset(2026,11,10,10,0,0,TimeSpan.Zero);await using var tx=await db.Database.BeginTransactionAsync();
  var receipt=new WorkOrder{Code="DEMO-SERIAL-IN-001",Kind=WorkKind.Receipt,Status=WorkStatus.PutAway,Partner="[DEMO] Nhà cung cấp serial",Reference="DEMO-SERIAL-PO",Owner="operator",Location=location,Sku=sku,Quantity=4,SerialRequired=true,Serial="DEMO-SN-001\nDEMO-SN-002\nDEMO-SN-003\nDEMO-SN-004",ScanVerified=true,StockPosted=true,CreatedBy=marker,QcBy=marker,CreatedAt=at,UpdatedAt=at,Note="Fictional opening history for local testing"};
  var delivery=new WorkOrder{Code="DEMO-SERIAL-OUT-001",Kind=WorkKind.Delivery,Status=WorkStatus.HandedOver,Partner="[DEMO] Khách hàng serial",Reference="DEMO-SERIAL-ORDER",Owner="operator",Location=location,Sku=sku,Quantity=1,SerialRequired=true,Serial="DEMO-SN-002",ScannedSerialsJson="[\"DEMO-SN-002\"]",ScanVerified=true,StockPosted=true,CreatedBy=marker,CreatedAt=at.AddHours(1),UpdatedAt=at.AddHours(1)};
  var returned=new WorkOrder{Code="DEMO-SERIAL-RMA-001",Kind=WorkKind.Rma,Status=WorkStatus.AwaitingReceipt,Partner="[DEMO] Khách hàng serial",Reference=delivery.Reference,Owner="operator",Location="RETURN-SERIAL",Sku=sku,Quantity=1,SerialRequired=true,Serial="DEMO-SN-002",CreatedBy="operator",ReturnReason="[DEMO] Đối chiếu serial theo đơn gốc",CreatedAt=at.AddHours(2),UpdatedAt=at.AddHours(2)};
  db.WorkOrders.AddRange(receipt,delivery,returned);db.InventoryBalances.Add(new InventoryBalance{Sku=sku,Product="[DEMO] Thiết bị quản lý serial",Location=location,OnHand=3,ReorderLevel=1});
  for(var i=1;i<=4;i++)
  {
   var key=$"DEMO-SN-{i:000}";db.SerialStocks.Add(new SerialStock{SerialKey=key,Sku=sku,Location=location,State=i==2?"Shipped":"InStock",ReceiptWorkOrderId=receipt.Id,LastDeliveryWorkOrderId=i==2?delivery.Id:null,LastDeliveryReference=i==2?delivery.Reference:null});
   db.SerialTraces.Add(new SerialTrace{SerialKey=key,WorkOrderId=receipt.Id,Reference=receipt.Reference,Action="PutAway",Actor=marker,Detail="Fictional demo opening receipt; not real business data",At=at});
   if(i==2)db.SerialTraces.Add(new SerialTrace{SerialKey=key,WorkOrderId=delivery.Id,Reference=delivery.Reference,Action="HandedOver",Actor=marker,Detail="Fictional source order for RMA test",At=at.AddHours(1)});
  }
  db.StockMovements.AddRange(new StockMovement{Sku=sku,Location=location,Quantity=4,Type=StockMovementType.Receipt,Reference=receipt.Code,Reason="Fictional demo opening",CreatedAt=at},new StockMovement{Sku=sku,Location=location,Quantity=-1,Type=StockMovementType.Delivery,Reference=delivery.Code,Reason="Fictional demo shipped unit",CreatedAt=at.AddHours(1)});
  var bytes=Encoding.ASCII.GetBytes("%PDF-1.7\nFictional local serial demo document; not a real customer order.");db.WorkOrderEvidence.Add(new WorkOrderEvidence{WorkOrderId=returned.Id,FileName="demo-serial-source.pdf",ContentType="application/pdf",Content=bytes,Sha256=Convert.ToHexString(SHA256.HashData(bytes)),UploadedBy=marker});
  db.AuditEvents.Add(new AuditEvent{Actor=marker,Action="DemoDataSeeded",Detail="Fictional serial receipt, dispatch and pending RMA; existing records preserved"});await db.SaveChangesAsync();await tx.CommitAsync();
 }
}
