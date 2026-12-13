using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Contracts;
using NexusOms.WmsRma.Api.Domain;
namespace NexusOms.WmsRma.Api.Services;
public partial class WmsService
{
 async Task<WorkOrder> RmaAsync(Guid id)=>await db.WorkOrders.SingleOrDefaultAsync(x=>x.Id==id&&x.Kind==WorkKind.Rma)??throw new InvalidOperationException("Không tìm thấy hồ sơ hoàn.");
 public async Task<WorkOrder> SetRmaIdentityAsync(Guid id,RmaIdentityInput input)
 {
  await using var tx=await db.Database.BeginTransactionAsync();var work=await RmaAsync(id);
  if(!GoodId(input.LegalEntityId)||!GoodId(input.ShopId)||!GoodId(input.OrderLineId)||input.Channel is not ("TIKTOK" or "SHOPEE" or "D2C")||input.Currency.Length!=3||!input.Currency.All(char.IsAsciiLetterUpper)||input.ExternalRmaId is not null&&!GoodId(input.ExternalRmaId))throw new InvalidOperationException("Cần pháp nhân, shop, kênh, dòng đơn và tiền tệ hợp lệ.");
  if(!await db.WorkOrderEvidence.AnyAsync(x=>x.Id==input.EvidenceId&&x.WorkOrderId==id))throw new InvalidOperationException("Chọn chứng từ đúng hồ sơ để xác minh định danh.");
  if(work.RmaShopId is not null){if(work.RmaLegalEntityId==input.LegalEntityId&&work.RmaShopId==input.ShopId&&work.RmaChannel==input.Channel&&work.RmaOrderLineId==input.OrderLineId&&work.RmaCurrency==input.Currency&&work.ExternalRmaId==input.ExternalRmaId&&work.RmaIdentityEvidenceId==input.EvidenceId)return work;throw new InvalidOperationException("Định danh đã khóa; không ghi đè nguồn đã xác minh.");}
  if(work.UpdatedAt!=input.ExpectedUpdatedAt)throw new InvalidOperationException("Hồ sơ đã đổi; tải lại trước khi xác minh.");
  work.RmaLegalEntityId=input.LegalEntityId;work.RmaShopId=input.ShopId;work.RmaChannel=input.Channel;work.RmaOrderLineId=input.OrderLineId;work.RmaCurrency=input.Currency;work.ExternalRmaId=input.ExternalRmaId;work.RmaIdentityEvidenceId=input.EvidenceId;work.UpdatedAt=DateTimeOffset.UtcNow;
  Audit("RMA identity verified",JsonSerializer.Serialize(new{id,input,actor=Actor}),id);await db.SaveChangesAsync();await tx.CommitAsync();return work;
 }
 public async Task<RmaHandoff> PrepareRmaHandoffAsync(Guid id,HandoffInput input)
 {
  if(!GoodId(input.RequestKey)||!GoodId(input.Reason,1000)||input.EvidenceIds is null||input.EvidenceIds.Length is <1 or >10)throw new InvalidOperationException("Cần mã yêu cầu, lý do và 1–10 chứng từ QC.");
  var hash=HashJson(new{id,input});await using var tx=await db.Database.BeginTransactionAsync();var replay=await db.RmaHandoffs.SingleOrDefaultAsync(x=>x.RequestKey==input.RequestKey);
  if(replay is not null){if(replay.PayloadHash!=hash||replay.CreatedBy!=Actor)throw new InvalidOperationException("Mã yêu cầu đã có nội dung/người lập khác.");return replay;}
  var work=await RmaAsync(id);if(work.UpdatedAt!=input.ExpectedUpdatedAt||work.RmaShopId is null||work.LastQcStatus is null||work.Status is WorkStatus.AwaitingReceipt or WorkStatus.PhysicallyReceived or WorkStatus.Cancelled)throw new InvalidOperationException("Cần định danh, QC đã chốt và đúng phiên bản hồ sơ.");
  var proof=await db.WorkOrderEvidence.Where(x=>x.WorkOrderId==id&&input.EvidenceIds.Contains(x.Id)).OrderBy(x=>x.Id).ToListAsync();if(proof.Count!=input.EvidenceIds.Distinct().Count()||proof.Sum(x=>(long)x.Content.Length)>20*1024*1024)throw new InvalidOperationException("Chứng từ không thuộc hồ sơ hoặc tổng dung lượng quá 20 MB.");
  var processor=work.RmaChannel=="D2C"?sourceConfiguration?["RmaFinance:Processor"]:"CHANNEL";if(processor is not ("CHANNEL" or "FIN"))throw new InvalidOperationException("D2C chưa chọn hệ thống xử lý tài chính.");
  var snapshot=new{work.Id,work.Code,work.Reference,work.Sku,work.Quantity,work.RmaLegalEntityId,work.RmaShopId,work.RmaChannel,work.RmaOrderLineId,work.RmaCurrency,work.ExternalRmaId,work.LastQcStatus,work.LastQcAt,work.QcBy,processor,proofs=proof.Select(x=>new{x.Id,x.FileName,x.ContentType,x.Sha256,size=x.Content.Length})};var snapshotHash=HashJson(snapshot);
  if(await db.RmaHandoffs.AnyAsync(x=>x.WorkOrderId==id&&x.SnapshotHash==snapshotHash))throw new InvalidOperationException("Gói QC này đã có; tải lại gói hiện hữu, không mở yêu cầu hoàn thứ hai.");
  var old=(await db.RmaHandoffs.Where(x=>x.WorkOrderId==id).ToListAsync()).OrderByDescending(x=>x.Version).FirstOrDefault();if(old?.Id!=input.CorrectionOfId)throw new InvalidOperationException("Bản bổ sung phải nối đúng gói QC mới nhất.");
  var root=work.RmaFinancialRequestKey??input.RequestKey;var packet=new RmaHandoff{WorkOrderId=id,RequestKey=input.RequestKey,RootRequestKey=root,PayloadHash=hash,SnapshotHash=snapshotHash,Version=(old?.Version??0)+1,CorrectionOfId=old?.Id,Processor=processor,Reason=input.Reason,CreatedBy=Actor,ProofIdsJson=JsonSerializer.Serialize(proof.Select(x=>x.Id)),ManifestJson=JsonSerializer.Serialize(new{financialRequestKey=root,revisionRequestKey=input.RequestKey,correctionOf=old?.Id,input.Reason,preparedBy=Actor,preparedAt=DateTimeOffset.UtcNow,status="READY_FOR_HANDOFF",paymentExecuted=false,snapshot})};
  work.RmaFinancialRequestKey=root;work.UpdatedAt=DateTimeOffset.UtcNow;db.RmaHandoffs.Add(packet);Audit("QC handoff packet prepared",JsonSerializer.Serialize(new{packet.Id,root,packet.Version,processor,paymentExecuted=false}),id);await db.SaveChangesAsync();await tx.CommitAsync();return packet;
 }
 public async Task<byte[]> DownloadRmaHandoffAsync(Guid id,Guid packetId)
 {
  var packet=await db.RmaHandoffs.SingleOrDefaultAsync(x=>x.Id==packetId&&x.WorkOrderId==id)??throw new InvalidOperationException("Không tìm thấy gói bàn giao.");var ids=JsonSerializer.Deserialize<Guid[]>(packet.ProofIdsJson)!;var proof=await db.WorkOrderEvidence.Where(x=>x.WorkOrderId==id&&ids.Contains(x.Id)).ToListAsync();if(proof.Count!=ids.Length)throw new InvalidOperationException("Thiếu chứng từ gốc trong gói bàn giao.");
  using var output=new MemoryStream();using(var zip=new ZipArchive(output,ZipArchiveMode.Create,true)){using(var writer=new StreamWriter(zip.CreateEntry("manifest.json").Open(),Encoding.UTF8)){await writer.WriteAsync(packet.ManifestJson);}foreach(var file in proof){await using var stream=zip.CreateEntry(file.Id+Path.GetExtension(file.FileName)).Open();await stream.WriteAsync(file.Content);}}return output.ToArray();
 }
 public async Task<RmaClosure> CloseRmaAsync(Guid id,CloseRmaInput input)
 {
  if(input.RequestId==Guid.Empty||!GoodId(input.Reason,1000))throw new InvalidOperationException("Cần request ID và lý do đóng hồ sơ.");var hash=HashJson(new{id,input});await using var tx=await db.Database.BeginTransactionAsync();var replay=await db.RmaClosures.SingleOrDefaultAsync(x=>x.RequestId==input.RequestId);if(replay is not null){if(replay.PayloadHash!=hash||replay.Actor!=Actor)throw new InvalidOperationException("Request ID đã có nội dung/người đóng khác.");return replay;}
  var work=await RmaAsync(id);if(work.UpdatedAt!=input.ExpectedUpdatedAt||work.RmaClosureId is not null)throw new InvalidOperationException("Hồ sơ đã thay đổi hoặc đã đóng.");if(new[]{work.CreatedBy,work.ReceivedBy,work.QcBy}.Contains(Actor))throw new InvalidOperationException("Người đóng phải độc lập với người lập, nhận và QC.");
  var exception=input.ExceptionEvidenceId is not null;if(work.Status is not (WorkStatus.Restocked or WorkStatus.Disposed)&&!(exception&&work.Status==WorkStatus.Cancelled))throw new InvalidOperationException("Chưa hoàn tất xử lý vật lý; kết quả hoàn tiền không được tự đóng phần kho.");
  RefundOutcome? outcome=null;if(exception){if(input.OutcomeId is not null||!GoodId(input.ExceptionAuthority)||!GoodId(input.ExceptionReference)||!await db.WorkOrderEvidence.AnyAsync(x=>x.Id==input.ExceptionEvidenceId&&x.WorkOrderId==id&&x.UploadedBy!=Actor))throw new InvalidOperationException("Ngoại lệ cần chứng từ của người khác, cơ quan duyệt và mã quyết định bên ngoài; không kiêm kết quả hoàn.");}
  else {
   if(work.RmaShopId is null||input.OutcomeId is null)throw new InvalidOperationException("Cần định danh và kết quả hoàn đã hoàn tất.");outcome=await db.RefundOutcomes.SingleOrDefaultAsync(x=>x.Id==input.OutcomeId);if(outcome is null||outcome.Version!=input.ExpectedOutcomeVersion||outcome.Status!="COMPLETED"||!await MatchesRefundAsync(work,outcome))throw new InvalidOperationException("Kết quả hoàn sai scope, chưa hoàn tất, đã đổi hoặc thuộc RMA khác.");
   var events=await db.RefundEvents.Where(x=>x.OutcomeId==outcome.Id&&x.Origin=="Manual").ToListAsync();if(events.Any(x=>x.RecordedBy==Actor))throw new InvalidOperationException("Người ghi kết quả nguồn không được tự đóng RMA.");
   var others=await db.RefundOutcomes.Where(x=>x.Id!=outcome.Id&&x.LegalEntityId==work.RmaLegalEntityId&&x.ShopId==work.RmaShopId&&x.Channel==work.RmaChannel&&x.OrderId==work.Reference&&x.OrderLineId==work.RmaOrderLineId&&x.Currency==work.RmaCurrency&&x.Status!="COMPLETED").ToListAsync();foreach(var other in others)if(await MatchesRefundAsync(work,other))throw new InvalidOperationException("Còn claim hoàn chưa giải quyết; xử lý nguồn hoặc bổ sung quyết định ngoại lệ.");outcome.BoundWorkOrderId=id;
  }
  var closure=new RmaClosure{WorkOrderId=id,RequestId=input.RequestId,PayloadHash=hash,OutcomeId=outcome?.Id,OutcomeEventId=outcome?.CurrentEventId,OutcomeAmountMinor=outcome?.AmountMinor,ExceptionEvidenceId=input.ExceptionEvidenceId,ExceptionAuthority=input.ExceptionAuthority,ExceptionReference=input.ExceptionReference,Reason=input.Reason,Actor=Actor};db.RmaClosures.Add(closure);work.RmaClosureId=closure.Id;work.UpdatedAt=DateTimeOffset.UtcNow;Audit("RMA business closed",JsonSerializer.Serialize(new{closure.Id,closure.OutcomeId,exception,physicalStockChanged=false,paymentExecuted=false}),id);await db.SaveChangesAsync();await tx.CommitAsync();return closure;
 }
}
