using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Data.Sqlite;
using NexusOms.WmsRma.Api.Contracts;
using NexusOms.WmsRma.Api.Domain;
namespace NexusOms.WmsRma.Api.Services;
public sealed class ImportRow
{
 public int Line{get;set;}public string SourceId{get;set;}="";public string PayloadHash{get;set;}="";public string RawJson{get;set;}="{}";public string InputJson{get;set;}="{}";public string Status{get;set;}="Ready";public string? Error{get;set;}public Guid? WorkOrderId{get;set;}
}
public sealed record CatalogImport(string Sku,string Product,string Uom,bool SerialRequired,int ExpectedVersion);
public partial class WmsService
{
 public async Task<WmsImportBatch> PreviewImportAsync(string dataset,string name,byte[] content)
 {
  if(!IsDataset(dataset)||content.Length is 0 or >5*1024*1024||!name.EndsWith(".csv",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Chọn CSV không rỗng, tối đa 5 MB và loại dữ liệu hợp lệ.");
  name=Path.GetFileName(name).Trim();if(name.Length is <1 or >200||name.Any(char.IsControl))throw new InvalidOperationException("Tên CSV không hợp lệ.");
  var authority=await ReadAuthorityAsync(dataset);var hash=Convert.ToHexString(SHA256.HashData(content));
  var same=await db.ImportBatches.Where(x=>x.Dataset==dataset&&x.Checksum==hash).ToListAsync();
  var replay=same.FirstOrDefault(x=>x.Status!="Previewed")??same.SingleOrDefault(x=>x.MappingVersion==authority.MappingVersion);if(replay is not null)return replay;
  string text;try{text=new UTF8Encoding(false,true).GetString(content).TrimStart('\uFEFF');}catch(DecoderFallbackException){throw new InvalidOperationException("CSV phải dùng UTF-8.");}
  using var parser=new TextFieldParser(new StringReader(text)){HasFieldsEnclosedInQuotes=true,TrimWhiteSpace=false};parser.SetDelimiters(",");
  var headers=parser.ReadFields()?.Select(x=>x.Trim()).ToArray()??[];
  var required=dataset=="Catalog"?new[]{"sourceId","sku","product","uom","serialRequired","expectedVersion"}:new[]{"sourceId","partner","reference","location","sku","quantity"};
  if(headers.Length>30||headers.Any(string.IsNullOrWhiteSpace)||headers.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=headers.Length||required.Any(x=>!headers.Contains(x,StringComparer.OrdinalIgnoreCase)))throw new InvalidOperationException("Header CSV thiếu cột bắt buộc hoặc trùng. Tải mẫu của loại dữ liệu đã chọn.");
  var rows=new List<ImportRow>();var seen=new Dictionary<string,string>(StringComparer.Ordinal);
  try
  {
   while(!parser.EndOfData)
   {
    if(rows.Count==1000)throw new InvalidOperationException("Mỗi batch tối đa 1.000 dòng.");
    var cells=parser.ReadFields()??[];var row=new ImportRow{Line=rows.Count+2,RawJson=JsonSerializer.Serialize(cells)};rows.Add(row);
    if(cells.Length!=headers.Length){row.Status="Rejected";row.Error="Số cột không khớp header.";continue;}
    var values=headers.Select((key,i)=>(key,value:cells[i].Trim())).ToDictionary(x=>x.key,x=>x.value,StringComparer.OrdinalIgnoreCase);string Get(string key)=>values.GetValueOrDefault(key)??"";
    row.SourceId=Get("sourceId");
    try
    {
     if(row.SourceId.Length is <1 or >200||values.Any(x=>x.Value.Length>2000))throw new InvalidOperationException("Cần sourceId tối đa 200 ký tự; giá trị cột tối đa 2.000 ký tự.");
     if(dataset=="Catalog")
     {
      if(!bool.TryParse(Get("serialRequired"),out var serial)||!int.TryParse(Get("expectedVersion"),NumberStyles.None,CultureInfo.InvariantCulture,out var version))throw new InvalidOperationException("serialRequired dùng true/false; expectedVersion là số nguyên không âm.");
      var input=new CatalogImport(Get("sku"),Get("product"),Get("uom"),serial,version);row.InputJson=JsonSerializer.Serialize(input);await ValidateCatalogImportAsync(input);
     }
     else
     {
      if(!int.TryParse(Get("quantity"),NumberStyles.None,CultureInfo.InvariantCulture,out var quantity)||quantity<=0)throw new InvalidOperationException("Số lượng là số nguyên dương.");
      if(Get("serialRequired")!=""&&!bool.TryParse(Get("serialRequired"),out _))throw new InvalidOperationException("serialRequired dùng true/false.");
      var kind=dataset=="ReceiptPlans"?WorkKind.Receipt:dataset=="DeliveryPlans"?WorkKind.Delivery:WorkKind.Rma;
      var input=new CreateWorkOrderRequest(kind,Get("partner"),Get("reference"),Get("owner")==""?Actor:Get("owner"),Get("location"),Get("sku"),quantity,Get("note"),Get("serial")==""?null:Get("serial"),Get("returnReason"),Get("serialRequired").Equals("true",StringComparison.OrdinalIgnoreCase));
      if(new[]{input.Partner,input.Reference,input.Location,input.Sku}.Any(x=>x.Length is <1 or >200))throw new InvalidOperationException("Cần đối tác, chứng từ, vị trí và SKU, tối đa 200 ký tự.");
      if(!await db.InventoryBalances.AnyAsync(x=>x.Sku==input.Sku))throw new InvalidOperationException("SKU chưa có catalog; nhập danh mục trước.");
      if(input.Serial is not null)SerialKeys(input.Serial);row.InputJson=JsonSerializer.Serialize(input);
     }
     row.PayloadHash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(row.InputJson)));
     if(seen.TryGetValue(row.SourceId,out var old)){if(old!=row.PayloadHash)throw new InvalidOperationException("sourceId trùng nhưng nội dung khác trong file.");row.Status="Duplicate";}
     else seen[row.SourceId]=row.PayloadHash;
     if(dataset!="Catalog")
     {
      var binding=await db.SourceBindings.AsNoTracking().SingleOrDefaultAsync(x=>x.Dataset==dataset&&x.Source=="Local"&&x.ExternalId==row.SourceId);
      if(binding is not null){if(binding.PayloadHash is not null&&binding.PayloadHash!=row.PayloadHash)throw new InvalidOperationException("sourceId đã có nội dung khác; không sửa đè chứng từ gốc.");row.Status="Duplicate";row.WorkOrderId=binding.WorkOrderId;}
     }
    }
    catch(InvalidOperationException e){row.Status="Rejected";row.Error=e.Message;}
   }
  }
  catch(MalformedLineException){throw new InvalidOperationException("CSV có dấu nháy hoặc cấu trúc dòng không hợp lệ.");}
  if(rows.Count==0)throw new InvalidOperationException("CSV không có dòng dữ liệu.");
  var batch=new WmsImportBatch{Dataset=dataset,FileName=Path.GetFileName(name),Checksum=hash,RawContent=content,MappingVersion=authority.MappingVersion,RowsJson=JsonSerializer.Serialize(rows),CreatedBy=Actor};db.ImportBatches.Add(batch);Audit("Import previewed",JsonSerializer.Serialize(new{batch.Id,dataset,hash,total=rows.Count}));await db.SaveChangesAsync();return batch;
 }
 public async Task<WmsImportBatch?> CommitImportAsync(Guid id,int version)
 {
  await using var tx=await db.Database.BeginTransactionAsync();var batch=await db.ImportBatches.SingleOrDefaultAsync(x=>x.Id==id);if(batch is null)return null;if(batch.Status!="Previewed")return batch;
  if(batch.Version!=version)throw new InvalidOperationException("Batch đã đổi phiên bản; tải lại trước khi commit.");
  var authority=await ReadAuthorityAsync(batch.Dataset);if(authority.Frozen||authority.Mode!="Local"||authority.MappingVersion!=batch.MappingVersion)throw new InvalidOperationException("Writer local đã khóa hoặc mapping thay đổi. Preview lại; không commit theo snapshot cũ.");
  var dataset=batch.Dataset;var rows=JsonSerializer.Deserialize<List<ImportRow>>(batch.RowsJson)!;
  foreach(var row in rows.Where(x=>x.Status!="Rejected"))
  {
   var savepoint="row_"+row.Line;await tx.CreateSavepointAsync(savepoint);
   try
   {
    if(dataset=="Catalog")row.Status=await ApplyCatalogImportAsync(JsonSerializer.Deserialize<CatalogImport>(row.InputJson)!)?"Accepted":"Duplicate";
    else
    {
     var binding=await db.SourceBindings.SingleOrDefaultAsync(x=>x.Dataset==dataset&&x.Source=="Local"&&x.ExternalId==row.SourceId);
     if(binding is not null)
     {
      var input=JsonSerializer.Deserialize<CreateWorkOrderRequest>(row.InputJson)!;var work=await db.WorkOrders.Include(x=>x.Inspection).SingleAsync(x=>x.Id==binding.WorkOrderId);var expected=work.ProcurementExpectedQuantity??work.Inspection?.ExpectedQuantity??work.Quantity;
      if(binding.PayloadHash is not null&&binding.PayloadHash!=row.PayloadHash||work.Sku!=input.Sku||work.Location!=input.Location||work.Reference!=input.Reference||expected!=input.Quantity)throw new InvalidOperationException("sourceId đã có nội dung khác; cần hồ sơ bù/đối chiếu thay vì nhập lại.");
      binding.PayloadHash=row.PayloadHash;row.Status="Duplicate";row.WorkOrderId=work.Id;
     }
     else
     {
      var input=JsonSerializer.Deserialize<CreateWorkOrderRequest>(row.InputJson)!;
      if(input.Kind==WorkKind.Receipt&&await db.ProcurementReceiptPlans.AnyAsync(x=>x.PurchaseOrderId==input.Reference))throw new InvalidOperationException("PO đã do Procurement cấp kế hoạch; không nhập thủ công trùng.");
      var work=await AddWorkOrderAsync(input);db.SourceBindings.Add(new SourceBinding{Dataset=dataset,Source="Local",ExternalId=row.SourceId,WorkOrderId=work.Id,PayloadHash=row.PayloadHash});row.WorkOrderId=work.Id;row.Status="Accepted";
     }
    }
    await db.SaveChangesAsync();await tx.ReleaseSavepointAsync(savepoint);
   }
   catch(Exception e) when(e is InvalidOperationException or DbUpdateException)
   {
    await tx.RollbackToSavepointAsync(savepoint);db.ChangeTracker.Clear();
    if(e is DbUpdateException{InnerException:SqliteException{SqliteErrorCode:5 or 6}})throw new InvalidOperationException("Có tác vụ nhập đồng thời; tải lại và commit lại cùng batch.");
    row.Status="Rejected";row.Error=e is InvalidOperationException?e.Message:"Dữ liệu đã có hoặc không còn phù hợp; xem chứng từ nguồn.";row.WorkOrderId=null;
   }
  }
  batch=await db.ImportBatches.SingleAsync(x=>x.Id==id);if(batch.Version!=version)throw new InvalidOperationException("Batch đã được xử lý đồng thời; tải lại.");
  batch.RowsJson=JsonSerializer.Serialize(rows);batch.Status=rows.Any(x=>x.Status=="Rejected")?rows.Any(x=>x.Status=="Accepted")?"Partial":"Rejected":rows.Any(x=>x.Status=="Accepted")?"Committed":"Duplicate";batch.Version++;batch.CommittedAt=DateTimeOffset.UtcNow;
  Audit("Import committed",JsonSerializer.Serialize(new{batch.Id,batch.Status,accepted=rows.Count(x=>x.Status=="Accepted"),duplicate=rows.Count(x=>x.Status=="Duplicate"),rejected=rows.Count(x=>x.Status=="Rejected")}));await db.SaveChangesAsync();await tx.CommitAsync();return batch;
 }
 private async Task ValidateCatalogImportAsync(CatalogImport input)
 {
  if(input.Sku.Length is <1 or >200||input.Product.Length is <1 or >300||input.Uom!="EA"||input.ExpectedVersion<0)throw new InvalidOperationException("Cần SKU/tên hợp lệ, đơn vị cơ sở EA và expectedVersion không âm.");
  var existing=await db.CatalogItems.AsNoTracking().SingleOrDefaultAsync(x=>x.Sku==input.Sku);
  if(existing is null){if(input.ExpectedVersion!=0)throw new InvalidOperationException("SKU mới dùng expectedVersion=0.");return;}
  if(existing.Product==input.Product&&existing.Uom==input.Uom&&existing.SerialRequired==input.SerialRequired)return;
  if(existing.Version!=input.ExpectedVersion)throw new InvalidOperationException("Catalog đã đổi version; không sửa đè nguồn cũ.");
  if(!input.SerialRequired&&(await db.SerialStocks.IgnoreQueryFilters().AnyAsync(x=>x.Sku==input.Sku)||await db.WorkOrders.AnyAsync(x=>x.Sku==input.Sku&&x.SerialRequired)))throw new InvalidOperationException("SKU đã có chuỗi serial; không tắt quản lý serial.");
 }
 private async Task<bool> ApplyCatalogImportAsync(CatalogImport input)
 {
  await ValidateCatalogImportAsync(input);var item=await db.CatalogItems.SingleOrDefaultAsync(x=>x.Sku==input.Sku);
  if(item is not null&&item.Product==input.Product&&item.Uom==input.Uom&&item.SerialRequired==input.SerialRequired)return false;
  if(item is null){item=new WmsCatalogItem{Sku=input.Sku,Product=input.Product,Uom=input.Uom,SerialRequired=input.SerialRequired};db.CatalogItems.Add(item);}else{item.Product=input.Product;item.Uom=input.Uom;item.SerialRequired=input.SerialRequired;item.Version++;}
  var balances=await db.InventoryBalances.Where(x=>x.Sku==input.Sku).ToListAsync();if(balances.Count==0)db.InventoryBalances.Add(new InventoryBalance{Sku=input.Sku,Product=input.Product,Location="MASTER",OnHand=0});else foreach(var row in balances)row.Product=input.Product;
  Audit("Catalog imported",JsonSerializer.Serialize(new{item.Sku,item.Product,item.Uom,item.SerialRequired,item.Version}));return true;
 }
 public static object ImportView(WmsImportBatch batch)
 {
  var rows=JsonSerializer.Deserialize<List<ImportRow>>(batch.RowsJson)!;return new{batch.Id,batch.Dataset,batch.FileName,batch.Checksum,batch.Status,batch.Version,batch.MappingVersion,batch.CreatedBy,batch.CreatedAt,batch.CommittedAt,total=rows.Count,accepted=rows.Count(x=>x.Status=="Accepted"),duplicate=rows.Count(x=>x.Status=="Duplicate"),rejected=rows.Count(x=>x.Status=="Rejected"),pending=rows.Count(x=>x.Status=="Ready"),rows};
 }
 public static string CsvCell(string? value){value??="";if(value.TrimStart().StartsWith('=')||value.TrimStart().StartsWith('+')||value.TrimStart().StartsWith('-')||value.TrimStart().StartsWith('@')||value.StartsWith('\t')||value.StartsWith('\r'))value="'"+value;return "\""+value.Replace("\"","\"\"")+"\"";}
}
