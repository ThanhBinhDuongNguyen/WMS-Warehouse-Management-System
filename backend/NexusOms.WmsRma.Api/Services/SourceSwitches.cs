using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Domain;
namespace NexusOms.WmsRma.Api.Services;
public sealed record OpenPlan(Guid Id,string Code,string Sku,string Location,string Reference,int Quantity,DateTimeOffset UpdatedAt);
public sealed record PlanMapping(Guid WorkOrderId,string ExternalId);
public sealed record SourceSwitchInput(string Dataset,string TargetMode,int ExpectedAuthorityVersion,string Checkpoint,string Reason,Guid RequestId,string? EvidenceFileName,string? EvidenceBase64);
public sealed record SourceReconcileInput(int ExpectedVersion,string Checkpoint,PlanMapping[] Mapping);
public partial class WmsService
{
 public bool ConnectedReady(string dataset)=>sourceConfiguration is not null&&(dataset switch{
  "ReceiptPlans"=>sourceConfiguration.GetValue<bool>("ProcurementIntegration:Enabled")&&sourceConfiguration["ProcurementIntegration:WarehouseId"]==db.CurrentWarehouse&&!string.IsNullOrWhiteSpace(sourceConfiguration["ProcurementIntegration:InboundToken"])&&!string.IsNullOrWhiteSpace(sourceConfiguration["ProcurementIntegration:ReceivingLocation"]),
  "DeliveryPlans"=>sourceConfiguration["OmsIntegration:WarehouseId"]==db.CurrentWarehouse&&!string.IsNullOrWhiteSpace(sourceConfiguration["OmsIntegration:Token"]),
  "RefundResults"=>sourceConfiguration["RefundIntegration:WarehouseId"]==db.CurrentWarehouse&&!string.IsNullOrWhiteSpace(sourceConfiguration["RefundIntegration:InboundToken"])&&!string.IsNullOrWhiteSpace(sourceConfiguration["RefundIntegration:LegalEntityId"]),_=>false});
 public async Task<List<OpenPlan>> OpenPlansAsync(string dataset)
 {
  var kind=dataset switch{"ReceiptPlans"=>WorkKind.Receipt,"DeliveryPlans"=>WorkKind.Delivery,"ReturnPlans" or "RefundResults"=>WorkKind.Rma,_=>(WorkKind)(-1)};
  return (await db.WorkOrders.AsNoTracking().Include(x=>x.Inspection).Where(x=>x.Kind==kind&&(dataset=="RefundResults"?x.RmaClosureId==null:!x.StockPosted&&x.Status!=WorkStatus.Cancelled&&x.Status!=WorkStatus.PutAway&&x.Status!=WorkStatus.HandedOver&&x.Status!=WorkStatus.Restocked&&x.Status!=WorkStatus.Disposed)).ToListAsync()).OrderBy(x=>x.Id).Select(x=>new OpenPlan(x.Id,x.Code,x.Sku,x.Location,x.Reference,x.ProcurementExpectedQuantity??x.Inspection?.ExpectedQuantity??x.Quantity,x.UpdatedAt)).ToList();
 }
 private async Task<string> SourceSnapshotAsync(string dataset)
 {
  var work=await OpenPlansAsync(dataset);var cases=(await db.Cases.AsNoTracking().Where(x=>x.Status!="Closed").Select(x=>new{x.Id,x.Version,x.Owner,x.DueAt,x.WorkOrderId}).ToListAsync()).OrderBy(x=>x.Id);return JsonSerializer.Serialize(new{work,cases},new JsonSerializerOptions(JsonSerializerDefaults.Web));
 }
 public async Task<SourceChange> FreezeSourceAsync(SourceSwitchInput input)
 {
  if(input.Dataset is not ("ReceiptPlans" or "DeliveryPlans" or "RefundResults")||input.TargetMode is not ("Local" or "Connected")||string.IsNullOrWhiteSpace(input.Checkpoint)||input.Checkpoint.Length>300||string.IsNullOrWhiteSpace(input.Reason)||input.Reason.Length>2000||input.RequestId==Guid.Empty)throw new InvalidOperationException("Chọn nguồn kế hoạch nhận/giao, checkpoint, lý do và request ID hợp lệ. RMA vật lý/catalog local không chuyển sang adapter chưa có.");
  var hash=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));await using var tx=await db.Database.BeginTransactionAsync();var replay=await db.SourceChanges.SingleOrDefaultAsync(x=>x.RequestId==input.RequestId);
  if(replay is not null){if(replay.PayloadHash!=hash||replay.ProposedBy!=Actor)throw new InvalidOperationException("Request ID đã có nội dung/người lập khác.");return replay;}
  if(input.TargetMode=="Connected"&&!ConnectedReady(input.Dataset))throw new InvalidOperationException("Adapter H01/H14/H12 chưa cấu hình đúng kho. Cấu hình kết nối trước khi khóa writer local.");
  var authority=await db.SourceAuthorities.SingleOrDefaultAsync(x=>x.Dataset==input.Dataset);if(authority is null){authority=await ReadAuthorityAsync(input.Dataset);db.SourceAuthorities.Add(authority);}
  if(authority.Version!=input.ExpectedAuthorityVersion||authority.Frozen||authority.Mode==input.TargetMode)throw new InvalidOperationException("Nguồn đã đổi, đang giữ hoặc không khác nguồn đích. Tải lại trước khi chuyển.");
  if(input.Dataset=="ReceiptPlans"&&await db.ProcurementPlanChanges.AnyAsync(x=>x.Status=="Prepared"))throw new InvalidOperationException("Cần kết thúc thay đổi PO đang prepare trước khi chuyển nguồn.");
  var proof=EvidenceFiles.Decode(input.EvidenceFileName,input.EvidenceBase64);authority.Frozen=true;authority.Version++;
  var item=new SourceChange{Dataset=input.Dataset,TargetMode=input.TargetMode,RequestId=input.RequestId,PayloadHash=hash,Reason=input.Reason.Trim(),Checkpoint=input.Checkpoint.Trim(),ProposedBy=Actor,AuthorityVersion=authority.Version,Sequence=authority.Sequence,SnapshotJson=await SourceSnapshotAsync(input.Dataset),EvidenceName=proof.Name,EvidenceType=proof.Type,EvidenceHash=proof.Hash,EvidenceContent=proof.Content};db.SourceChanges.Add(item);
  Audit("Source frozen",JsonSerializer.Serialize(new{item.Id,item.Dataset,from=authority.Mode,item.TargetMode,item.Checkpoint,proof.Hash,actor=Actor}));await db.SaveChangesAsync();await tx.CommitAsync();return item;
 }
 public async Task<SourceChange?> ReconcileSourceAsync(Guid id,SourceReconcileInput input)
 {
  if(input.Mapping is null||input.Mapping.Length>2000||string.IsNullOrWhiteSpace(input.Checkpoint)||input.Checkpoint.Length>300)throw new InvalidOperationException("Cần mapping đầy đủ và checkpoint hợp lệ.");
  await using var tx=await db.Database.BeginTransactionAsync();var item=await db.SourceChanges.SingleOrDefaultAsync(x=>x.Id==id);if(item is null)return null;
  if(item.ProposedBy!=Actor||item.Version!=input.ExpectedVersion||item.Status is not ("Frozen" or "Reconciled" or "Approved"))throw new InvalidOperationException("Chỉ người lập đối chiếu lại; cần phiên bản và trạng thái đang chuyển nguồn.");
  var authority=await db.SourceAuthorities.SingleAsync(x=>x.Dataset==item.Dataset);if(!authority.Frozen||authority.Version!=item.AuthorityVersion)throw new InvalidOperationException("Authority đã thay đổi; không đối chiếu theo hồ sơ cũ.");
  var work=await OpenPlansAsync(item.Dataset);var mapping=input.Mapping.Select(x=>x with{ExternalId=x.ExternalId?.Trim()??""}).OrderBy(x=>x.WorkOrderId).ToArray();
  if(mapping.Any(x=>x.ExternalId.Length is <1 or >200||x.ExternalId.Any(char.IsControl))||mapping.Select(x=>x.WorkOrderId).Distinct().Count()!=mapping.Length||mapping.Select(x=>x.ExternalId).Distinct(StringComparer.Ordinal).Count()!=mapping.Length||!mapping.Select(x=>x.WorkOrderId).SequenceEqual(work.Select(x=>x.Id)))throw new InvalidOperationException("Mapping phải phủ đúng từng hồ sơ đang mở; không thiếu/trùng ID hoặc source ID.");
  foreach(var row in mapping){var binding=await db.SourceBindings.SingleOrDefaultAsync(x=>x.Dataset==item.Dataset&&x.Source==item.TargetMode&&x.ExternalId==row.ExternalId);if(binding is not null&&binding.WorkOrderId!=row.WorkOrderId)throw new InvalidOperationException("Source ID đã gắn chứng từ khác; không tái sử dụng để nhân đôi hoặc xóa lịch sử.");}
  item.MappingJson=JsonSerializer.Serialize(mapping);item.Checkpoint=input.Checkpoint.Trim();item.SnapshotJson=await SourceSnapshotAsync(item.Dataset);item.Sequence=authority.Sequence;item.ReviewedBy=null;item.ReviewReason=null;item.Status="Reconciled";item.Version++;
  Audit("Source reconciled",JsonSerializer.Serialize(new{item.Id,item.Checkpoint,mapping,item.Version,actor=Actor}));await db.SaveChangesAsync();await tx.CommitAsync();return item;
 }
 public async Task<SourceChange?> ReviewSourceAsync(Guid id,int version,bool approve,string reason)
 {
  if(string.IsNullOrWhiteSpace(reason)||reason.Length>2000)throw new InvalidOperationException("Cần lý do quyết định.");await using var tx=await db.Database.BeginTransactionAsync();var item=await db.SourceChanges.SingleOrDefaultAsync(x=>x.Id==id);if(item is null)return null;
  if(item.ProposedBy==Actor)throw new InvalidOperationException("Người lập không tự duyệt hoặc từ chối chuyển nguồn.");
  var target=approve?"Approved":"Rejected";if(item.Status==target&&item.Version==version+1&&item.ReviewedBy==Actor&&item.ReviewReason==reason.Trim())return item;
  if(item.Version!=version||item.Status!="Reconciled")throw new InvalidOperationException("Cần đối chiếu đúng phiên bản trước khi duyệt.");var authority=await db.SourceAuthorities.SingleAsync(x=>x.Dataset==item.Dataset);
  if(!authority.Frozen||authority.Version!=item.AuthorityVersion)throw new InvalidOperationException("Authority đã thay đổi.");
  if(approve&&(authority.Sequence!=item.Sequence||item.SnapshotJson!=await SourceSnapshotAsync(item.Dataset)))throw new InvalidOperationException("Hồ sơ vật lý/ngoại lệ thay đổi sau đối chiếu; người lập phải đối chiếu lại và checker duyệt lại.");
  item.Status=target;item.ReviewedBy=Actor;item.ReviewReason=reason.Trim();item.Version++;if(!approve){authority.Frozen=false;authority.Version++;}
  Audit("Source reviewed",JsonSerializer.Serialize(new{item.Id,item.Status,item.Version,item.ReviewedBy,item.ReviewReason,item.Checkpoint}));await db.SaveChangesAsync();await tx.CommitAsync();return item;
 }
 public async Task<SourceChange?> ActivateSourceAsync(Guid id,int version)
 {
  await using var tx=await db.Database.BeginTransactionAsync();var item=await db.SourceChanges.SingleOrDefaultAsync(x=>x.Id==id);if(item is null)return null;if(item.Status=="Activated"&&item.Version==version+1)return item;
  if(item.Version!=version||item.Status!="Approved"||item.ReviewedBy is null||item.ReviewedBy==item.ProposedBy)throw new InvalidOperationException("Nguồn cần phê duyệt độc lập đúng phiên bản trước khi kích hoạt.");
  var authority=await db.SourceAuthorities.SingleAsync(x=>x.Dataset==item.Dataset);if(!authority.Frozen||authority.Version!=item.AuthorityVersion||authority.Sequence!=item.Sequence||item.SnapshotJson!=await SourceSnapshotAsync(item.Dataset))throw new InvalidOperationException("Dữ liệu thay đổi sau duyệt; đối chiếu và duyệt lại, không rollback mù.");
  foreach(var row in JsonSerializer.Deserialize<PlanMapping[]>(item.MappingJson)!)
  {
   var binding=await db.SourceBindings.SingleOrDefaultAsync(x=>x.Dataset==item.Dataset&&x.Source==item.TargetMode&&x.ExternalId==row.ExternalId);if(binding is not null){if(binding.WorkOrderId!=row.WorkOrderId)throw new InvalidOperationException("Mapping đã có chủ khác.");continue;}
   db.SourceBindings.Add(new SourceBinding{Dataset=item.Dataset,Source=item.TargetMode,ExternalId=row.ExternalId,WorkOrderId=row.WorkOrderId,SourceChangeId=item.Id});
  }
  authority.Mode=item.TargetMode;authority.Frozen=false;authority.MappingVersion++;authority.Version++;authority.Checkpoint=item.Checkpoint;item.Status="Activated";item.ActivatedAt=DateTimeOffset.UtcNow;item.Version++;
  Audit("Source activated",JsonSerializer.Serialize(new{item.Id,item.Dataset,authority.Mode,authority.MappingVersion,authority.Checkpoint,authority.Sequence,actor=Actor}));await db.SaveChangesAsync();await tx.CommitAsync();return item;
 }
 public async Task<SourceChange?> CancelSourceAsync(Guid id,int version,string reason)
 {
  if(string.IsNullOrWhiteSpace(reason)||reason.Length>2000)throw new InvalidOperationException("Cần lý do hủy.");await using var tx=await db.Database.BeginTransactionAsync();var item=await db.SourceChanges.SingleOrDefaultAsync(x=>x.Id==id);if(item is null)return null;
  if(item.ProposedBy!=Actor||item.Version!=version||item.Status is not ("Frozen" or "Reconciled" or "Approved"))throw new InvalidOperationException("Chỉ hủy hồ sơ chưa kích hoạt của người lập, đúng phiên bản. Nguồn đã hoạt động phải lập lần chuyển mới và đối chiếu giao dịch mới.");
  var authority=await db.SourceAuthorities.SingleAsync(x=>x.Dataset==item.Dataset);if(!authority.Frozen||authority.Version!=item.AuthorityVersion)throw new InvalidOperationException("Authority không còn ở lần giữ này.");authority.Frozen=false;authority.Version++;item.Status="Cancelled";item.Version++;
  Audit("Source switch cancelled",JsonSerializer.Serialize(new{item.Id,reason,actor=Actor}));await db.SaveChangesAsync();await tx.CommitAsync();return item;
 }
 public static object SourceChangeView(SourceChange x)=>new{x.Id,x.Dataset,x.TargetMode,x.Status,x.Version,x.AuthorityVersion,x.Sequence,x.Reason,x.Checkpoint,x.ProposedBy,x.ReviewedBy,x.ReviewReason,x.EvidenceName,x.EvidenceHash,x.CreatedAt,x.ActivatedAt,mapping=JsonSerializer.Deserialize<PlanMapping[]>(x.MappingJson),snapshot=JsonSerializer.Deserialize<JsonElement>(x.SnapshotJson)};
}
