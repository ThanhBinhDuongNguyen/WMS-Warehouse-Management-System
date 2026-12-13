using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Contracts;
using NexusOms.WmsRma.Api.Domain;
namespace NexusOms.WmsRma.Api.Services;
public partial class WmsService
{
 public static string DatasetOf(WorkKind kind)=>kind switch{WorkKind.Receipt=>"ReceiptPlans",WorkKind.Delivery=>"DeliveryPlans",WorkKind.Rma=>"ReturnPlans",_=>throw new InvalidOperationException("Loại dữ liệu không hợp lệ.")};
 public static bool IsDataset(string value)=>value is "ReceiptPlans" or "DeliveryPlans" or "ReturnPlans" or "Catalog";
 public async Task<SourceAuthority> ReadAuthorityAsync(string dataset)
 {
  var existing=await db.SourceAuthorities.AsNoTracking().SingleOrDefaultAsync(x=>x.Dataset==dataset);if(existing is not null)return existing;
  var mode=dataset=="RefundResults"&&ConnectedReady(dataset)&&!await db.RefundOutcomes.AnyAsync()?"Connected":"Local";
  return new SourceAuthority{WarehouseId=db.CurrentWarehouse,Dataset=dataset,Mode=mode};
 }
 private async Task RequireRefundWriterAsync(string origin)
 {
  var authority=await db.SourceAuthorities.SingleOrDefaultAsync(x=>x.Dataset=="RefundResults");if(authority is null){authority=await ReadAuthorityAsync("RefundResults");db.SourceAuthorities.Add(authority);}
  if(authority.Frozen||authority.Mode!=origin)throw new InvalidOperationException("Nguồn kết quả hoàn đã giữ/chuyển writer; không nhập từ nguồn cũ. WMS chỉ ghi nhận kết quả, không chi tiền.");authority.Sequence++;
 }
 private async Task RequirePlanWriterAsync(WorkKind kind,string source)
 {
  var dataset=DatasetOf(kind);var authority=await db.SourceAuthorities.SingleOrDefaultAsync(x=>x.Dataset==dataset);
  if(authority is null){authority=new SourceAuthority{Dataset=dataset};db.SourceAuthorities.Add(authority);}
  if(authority.Frozen||authority.Mode!=source)throw new InvalidOperationException("Nguồn lập kế hoạch đã bị khóa hoặc chuyển writer. Tiếp tục hồ sơ vật lý cũ; không tạo kế hoạch từ nguồn này.");
  authority.Sequence++;
 }
 private static string PlanHash(CreateWorkOrderRequest request)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
 private async Task<WorkOrder> ConnectedWorkAsync(CreateWorkOrderRequest request,string externalId)
 {
  var dataset=DatasetOf(request.Kind);var hash=PlanHash(request);var binding=await db.SourceBindings.SingleOrDefaultAsync(x=>x.Dataset==dataset&&x.Source=="Connected"&&x.ExternalId==externalId);
  if(binding is not null)
  {
   await RequirePlanWriterAsync(request.Kind,"Connected");var work=await db.WorkOrders.Include(x=>x.Inspection).SingleAsync(x=>x.Id==binding.WorkOrderId);
   var expected=work.ProcurementExpectedQuantity??work.Inspection?.ExpectedQuantity??work.Quantity;
   if(binding.PayloadHash is not null&&binding.PayloadHash!=hash||work.Kind!=request.Kind||work.Sku!=request.Sku||work.Location!=request.Location||work.Reference!=request.Reference||expected!=request.Quantity)throw new InvalidOperationException("Mapping nguồn không khớp SKU/vị trí/chứng từ/lượng gốc; cần đối chiếu, không nhận thêm hoặc giữ tồn lần hai.");
   if(work.Kind==WorkKind.Delivery&&work.StockHold==WorkStockHold.None&&!work.StockPosted)
   {
    if(work.Status==WorkStatus.Packed)throw new InvalidOperationException("Phiếu đã pack nhưng thiếu giữ tồn; cần điều tra hồ sơ thay vì nhận mapping.");
    await ReserveAsync(work);if(work.Status==WorkStatus.Picking)await ReserveDeliverySerialsAsync(work);
   }
   binding.PayloadHash=hash;return work;
  }
  var item=await AddWorkOrderAsync(request,"Connected");db.SourceBindings.Add(new SourceBinding{Dataset=dataset,Source="Connected",ExternalId=externalId,WorkOrderId=item.Id,PayloadHash=hash});return item;
 }
}
