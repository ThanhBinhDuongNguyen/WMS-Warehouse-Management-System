using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Contracts;
using NexusOms.WmsRma.Api.Domain;
namespace NexusOms.WmsRma.Api.Services;
public sealed record RefundRecordResult(Guid OutcomeId,Guid EventId,int Version,string ProjectionStatus,bool Applied);
public partial class WmsService
{
 static bool GoodId(string? value,int max=200)=>!string.IsNullOrWhiteSpace(value)&&value.Length<=max&&value==value.Trim()&&!value.Any(char.IsControl);
 static string HashJson(object value)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
 static bool ScopeMatches(WorkOrder work,RefundOutcome outcome)=>work.RmaLegalEntityId==outcome.LegalEntityId&&work.RmaShopId==outcome.ShopId&&work.RmaChannel==outcome.Channel&&work.Reference==outcome.OrderId&&work.RmaOrderLineId==outcome.OrderLineId&&work.RmaCurrency==outcome.Currency;
 static bool RmaReferenceMatches(WorkOrder work,string? reference)=>reference is null||reference==work.Code||reference==work.ExternalRmaId||Guid.TryParse(reference,out var guid)&&guid==work.Id;
 async Task<bool> MatchesRefundAsync(WorkOrder work,RefundOutcome outcome)
 {
  if(!ScopeMatches(work,outcome)||outcome.BoundWorkOrderId is Guid bound&&bound!=work.Id)return false;
  return RmaReferenceMatches(work,outcome.ExternalRmaId)||await db.SourceBindings.AnyAsync(x=>x.Dataset=="RefundResults"&&x.WorkOrderId==work.Id&&x.ExternalId==outcome.ExternalRmaId);
 }
 public void ReopenRma(WorkOrder work,string reason,Guid? outcomeId=null,Guid? eventId=null)
 {
  if(work.RmaClosureId is not Guid previous)return;
  db.RmaClosures.Add(new RmaClosure{WorkOrderId=work.Id,Kind="Reopened",PreviousClosureId=previous,OutcomeId=outcomeId,OutcomeEventId=eventId,Reason=reason,Actor=Actor});work.RmaClosureId=null;work.UpdatedAt=DateTimeOffset.UtcNow;
  Audit("RMA business closure reopened",JsonSerializer.Serialize(new{work.Code,previous,reason,outcomeId,eventId,physicalStockChanged=false}),work.Id);
 }
 public async Task<RefundRecordResult> RecordManualRefundAsync(ManualRefundInput input)
 {
  if(input.RequestId==Guid.Empty)throw new InvalidOperationException("Cần request ID.");var proof=EvidenceFiles.Decode(input.EvidenceFileName,input.EvidenceBase64);
  return await RecordRefundAsync(input.LegalEntityId,input.Data,input.OccurredAt,DateTimeOffset.UtcNow,"MANUAL_EXTERNAL","manual:"+input.RequestId,"manual:"+input.RequestId,HashJson(input),JsonSerializer.Serialize(input with{EvidenceBase64=null}),"Manual",proof);
 }
 public async Task<RefundRecordResult> RecordH12Async(RefundEnvelope input)
 {
  if(input.ContractId!="H12"||input.SchemaVersion!=2||input.Kind!="EVENT"||input.Target!="WMS"||!GoodId(input.Source)||!GoodId(input.MessageId)||!GoodId(input.IdempotencyKey)||!GoodId(input.CorrelationId)||!input.OccurredAt.EndsWith('Z')||!input.RecordedAt.EndsWith('Z')||!DateTimeOffset.TryParse(input.OccurredAt,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var occurred)||!DateTimeOffset.TryParse(input.RecordedAt,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var recorded))throw new InvalidOperationException("Envelope H12 r2, ID và thời điểm UTC không hợp lệ.");
  return await RecordRefundAsync(input.LegalEntityId,input.Data,occurred,recorded,input.Source,input.MessageId,input.IdempotencyKey,HashJson(input),JsonSerializer.Serialize(input),"H12",null);
 }
 async Task<RefundRecordResult> RecordRefundAsync(string legal,RefundData data,DateTimeOffset occurred,DateTimeOffset recorded,string carrier,string message,string key,string hash,string raw,string origin,(string Name,string Type,byte[] Content,string Hash)? proof)
 {
  long amount=0;var validAmount=data.AmountMinor.ValueKind==JsonValueKind.Number?data.AmountMinor.TryGetInt64(out amount):origin=="Manual"&&data.AmountMinor.ValueKind==JsonValueKind.String&&long.TryParse(data.AmountMinor.GetString(),NumberStyles.None,CultureInfo.InvariantCulture,out amount);
  if(!GoodId(legal)||!GoodId(data.RefundId)||!GoodId(data.OrderId)||!GoodId(data.OrderLineId)||!GoodId(data.ShopId)||data.RmaId is not null&&!GoodId(data.RmaId)||!validAmount||amount<0||data.Currency.Length!=3||!data.Currency.All(char.IsAsciiLetter)||data.Currency!=data.Currency.ToUpperInvariant()||data.Status is not ("PENDING" or "COMPLETED" or "FAILED" or "REVERSED")||data.Authority is not ("CHANNEL" or "INTERNAL")||data.Channel is not ("TIKTOK" or "SHOPEE" or "D2C")||data.Authority=="CHANNEL"&&!GoodId(data.SourceRefundId)||data.Channel!="D2C"&&data.Authority!="CHANNEL"||occurred.Year is <2000 or >2100||recorded<occurred||occurred>DateTimeOffset.UtcNow.AddMinutes(5))throw new InvalidOperationException("Kết quả nguồn thiếu ID/scope, tiền nguyên không âm, tiền tệ hoặc trạng thái hợp lệ. Marketplace phải dùng authority CHANNEL và mã hoàn bên ngoài.");
  if(data.Authority=="INTERNAL"&&sourceConfiguration?["RmaFinance:Processor"]!="FIN")throw new InvalidOperationException("D2C chưa chọn Finance làm hệ thống xử lý tiền; WMS không được tự mở luồng duyệt/chi tiền.");
  var external=data.Authority=="CHANNEL"?data.SourceRefundId!:data.RefundId;
  await using var tx=await db.Database.BeginTransactionAsync();var replay=await db.RefundEvents.SingleOrDefaultAsync(x=>x.CarrierSource==carrier&&(x.MessageId==message||x.IdempotencyKey==key));
  if(replay is not null){if(replay.PayloadHash!=hash||origin=="Manual"&&replay.RecordedBy!=Actor)throw new InvalidOperationException("Message/idempotency key đã có payload hoặc người ghi khác.");return JsonSerializer.Deserialize<RefundRecordResult>(replay.ResultJson)!;}
  await RequireRefundWriterAsync(origin=="Manual"?"Local":"Connected");
  var outcome=await db.RefundOutcomes.SingleOrDefaultAsync(x=>x.LegalEntityId==legal&&x.ShopId==data.ShopId&&x.Channel==data.Channel&&x.Authority==data.Authority&&x.ExternalRefundId==external);var fresh=outcome is null;
  if(outcome is null){outcome=new RefundOutcome{LegalEntityId=legal,ShopId=data.ShopId,Channel=data.Channel,Authority=data.Authority,ExternalRefundId=external,RefundId=data.RefundId,OrderId=data.OrderId,OrderLineId=data.OrderLineId,ExternalRmaId=data.RmaId,Currency=data.Currency,RecordedBy=Actor};db.RefundOutcomes.Add(outcome);}
  else if(outcome.OrderId!=data.OrderId||outcome.OrderLineId!=data.OrderLineId||outcome.Currency!=data.Currency||outcome.ExternalRmaId is not null&&data.RmaId is not null&&outcome.ExternalRmaId!=data.RmaId)throw new InvalidOperationException("Mã hoàn nguồn đã thuộc đơn/dòng/tiền tệ/RMA khác; không tạo claim thứ hai hoặc ghi đè định danh.");
  var ev=new RefundOutcomeEvent{OutcomeId=outcome.Id,CarrierSource=carrier,MessageId=message,IdempotencyKey=key,PayloadHash=hash,Origin=origin,RecordedBy=Actor,Status=data.Status,AmountMinor=amount,OccurredAt=occurred,RecordedAt=recorded,RawJson=raw,ResultJson="{}",EvidenceName=proof?.Name,EvidenceType=proof?.Type,EvidenceHash=proof?.Hash,EvidenceContent=proof?.Content};db.RefundEvents.Add(ev);
  var later=fresh||occurred>outcome.OccurredAt||occurred==outcome.OccurredAt&&recorded>outcome.RecordedAt;var tie=!fresh&&occurred==outcome.OccurredAt&&recorded==outcome.RecordedAt;var ambiguous=tie&&(outcome.Status!=data.Status||outcome.AmountMinor!=amount);var changed=fresh||outcome.Status!=data.Status||outcome.AmountMinor!=amount;
  if(later||ambiguous)
  {
   if(!fresh)outcome.Version++;outcome.OccurredAt=occurred;outcome.RecordedAt=recorded;
   if(changed||ambiguous){outcome.AmountMinor=amount;outcome.Status=ambiguous?"CONFLICT":data.Status;outcome.CurrentEventId=ev.Id;outcome.RecordedBy=Actor;outcome.Origin=origin;}
   outcome.ExternalRmaId??=data.RmaId;
   if(outcome.BoundWorkOrderId is null&&outcome.ExternalRmaId is not null)
   {
    var candidates=await db.WorkOrders.Where(x=>x.Kind==WorkKind.Rma&&x.RmaLegalEntityId==legal&&x.RmaShopId==data.ShopId&&x.RmaChannel==data.Channel&&x.Reference==data.OrderId&&x.RmaOrderLineId==data.OrderLineId&&x.RmaCurrency==data.Currency).ToListAsync();var matches=new List<WorkOrder>();foreach(var work in candidates)if(await MatchesRefundAsync(work,outcome))matches.Add(work);if(matches.Count==1)outcome.BoundWorkOrderId=matches[0].Id;
   }
   if(!fresh&&changed&&outcome.BoundWorkOrderId is Guid workId){var work=await db.WorkOrders.SingleOrDefaultAsync(x=>x.Id==workId);if(work?.RmaClosureId is Guid closureId&&await db.RmaClosures.AnyAsync(x=>x.Id==closureId&&x.OutcomeId==outcome.Id))ReopenRma(work,"Nguồn hoàn thay đổi trạng thái/số tiền sau khi đã khép RMA; cần đối chiếu lại.",outcome.Id,ev.Id);}
  }
  if((later||ambiguous)&&outcome.Status!="COMPLETED")
  {
   var closed=await db.WorkOrders.Where(x=>x.Kind==WorkKind.Rma&&x.RmaClosureId!=null&&x.RmaLegalEntityId==legal&&x.RmaShopId==data.ShopId&&x.RmaChannel==data.Channel&&x.Reference==data.OrderId&&x.RmaOrderLineId==data.OrderLineId&&x.RmaCurrency==data.Currency).ToListAsync();
   foreach(var work in closed)if(await MatchesRefundAsync(work,outcome))ReopenRma(work,"Có claim hoàn chưa giải quyết từ nguồn; cần đối chiếu lại hồ sơ.",outcome.Id,ev.Id);
  }
  var result=new RefundRecordResult(outcome.Id,ev.Id,outcome.Version,outcome.Status,later||ambiguous);ev.ResultJson=JsonSerializer.Serialize(result);Audit("Refund outcome recorded without payment",JsonSerializer.Serialize(new{outcomeId=outcome.Id,eventId=ev.Id,outcome.Status,origin,applied=later||ambiguous,physicalStockChanged=false,financialPosting=false}));await db.SaveChangesAsync();await tx.CommitAsync();return result;
 }
 public static object RefundView(RefundOutcome x)=>new{x.Id,x.LegalEntityId,x.Channel,x.ShopId,x.Authority,x.ExternalRefundId,x.RefundId,x.OrderId,x.OrderLineId,x.ExternalRmaId,x.Currency,amountMinor=x.AmountMinor.ToString(CultureInfo.InvariantCulture),x.Status,x.Version,x.Origin,x.RecordedBy,x.BoundWorkOrderId,x.OccurredAt,x.RecordedAt};
}
