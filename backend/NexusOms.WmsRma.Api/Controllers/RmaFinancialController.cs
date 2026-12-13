using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Contracts;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Domain;
using NexusOms.WmsRma.Api.Security;
using NexusOms.WmsRma.Api.Services;
namespace NexusOms.WmsRma.Api.Controllers;
[ApiController,Authorize,ServiceFilter(typeof(WmsCsrfFilter)),Route("api/wms/work-orders/{id:guid}/financial")]
public sealed class RmaFinancialController(WmsDbContext db,WmsService service):ControllerBase
{
 [HttpGet] public async Task<IActionResult> Get(Guid id){var work=await db.WorkOrders.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id&&x.Kind==WorkKind.Rma);if(work is null)return NotFound();
 var candidates=await db.RefundOutcomes.AsNoTracking().Where(x=>x.LegalEntityId==work.RmaLegalEntityId&&x.ShopId==work.RmaShopId&&x.Channel==work.RmaChannel&&x.OrderId==work.Reference&&x.OrderLineId==work.RmaOrderLineId&&x.Currency==work.RmaCurrency&&(x.BoundWorkOrderId==null||x.BoundWorkOrderId==id)).ToListAsync();var outcomes=candidates.Where(x=>x.ExternalRmaId is null||x.ExternalRmaId==work.Code||x.ExternalRmaId==work.ExternalRmaId||x.ExternalRmaId==id.ToString()).Select(WmsService.RefundView);var handoffs=await db.RmaHandoffs.AsNoTracking().Where(x=>x.WorkOrderId==id).ToListAsync();var closures=await db.RmaClosures.AsNoTracking().Where(x=>x.WorkOrderId==id).ToListAsync();return Ok(new{work=new{work.Id,work.Code,work.Reference,work.UpdatedAt,work.Status,work.CreatedBy,work.ReceivedBy,work.QcBy,work.LastQcStatus,work.LastQcAt,work.RmaLegalEntityId,work.RmaShopId,work.RmaChannel,work.RmaOrderLineId,work.RmaCurrency,work.ExternalRmaId,work.RmaFinancialRequestKey,work.RmaClosureId,physicalCompleted=work.Status is WorkStatus.Restocked or WorkStatus.Disposed},outcomes,handoffs=handoffs.OrderByDescending(x=>x.Version),closures=closures.OrderByDescending(x=>x.CreatedAt),source=await service.ReadAuthorityAsync("RefundResults")});}
 async Task<IActionResult> Change(Func<Task<object>> action){try{return Ok(await action());}catch(InvalidOperationException e){return Conflict(new{error=e.Message});}catch(DbUpdateException){return Conflict(new{error="Dữ liệu đã thay đổi đồng thời; tải lại và kiểm tra lịch sử trước khi thử lại."});}}
 [HttpPost("identity"),Authorize(Roles=WmsRoles.Write)]public Task<IActionResult> Identity(Guid id,RmaIdentityInput input)=>Change(async()=>await service.SetRmaIdentityAsync(id,input));
 [HttpPost("handoffs"),Authorize(Roles=WmsRoles.Write)]public Task<IActionResult> Handoff(Guid id,HandoffInput input)=>Change(async()=>await service.PrepareRmaHandoffAsync(id,input));
 [HttpGet("handoffs/{packetId:guid}/download"),Authorize(Roles=WmsRoles.Write)]public async Task<IActionResult> Download(Guid id,Guid packetId){try{return File(await service.DownloadRmaHandoffAsync(id,packetId),"application/zip",$"QC-{packetId}.zip");}catch(InvalidOperationException e){return NotFound(new{error=e.Message});}}
 [HttpPost("close"),Authorize(Roles=WmsRoles.Supervisor)]public Task<IActionResult> Close(Guid id,CloseRmaInput input)=>Change(async()=>await service.CloseRmaAsync(id,input));
}
[ApiController,Authorize,ServiceFilter(typeof(WmsCsrfFilter)),Route("api/wms/refund-results")]
public sealed class RefundResultsController(WmsDbContext db,WmsService service):ControllerBase
{
 [HttpPost,Authorize(Roles=WmsRoles.Supervisor),RequestSizeLimit(8*1024*1024)]public async Task<IActionResult> Record(ManualRefundInput input){try{return Ok(await service.RecordManualRefundAsync(input));}catch(InvalidOperationException e){return Conflict(new{error=e.Message});}catch(DbUpdateException){return Conflict(new{error="Kết quả nguồn đã thay đổi; tải lại, giữ request ID để thử lại."});}}
 [HttpGet("{id:guid}/events")]public async Task<IActionResult> Events(Guid id){if(!await db.RefundOutcomes.AnyAsync(x=>x.Id==id))return NotFound();return Ok((await db.RefundEvents.AsNoTracking().Where(x=>x.OutcomeId==id).Select(x=>new{x.Id,x.OutcomeId,x.CarrierSource,x.MessageId,x.Origin,x.RecordedBy,x.Status,amountMinor=x.AmountMinor.ToString(),x.OccurredAt,x.RecordedAt,x.ReceivedAt,x.EvidenceName,x.EvidenceHash}).ToListAsync()).OrderByDescending(x=>x.ReceivedAt));}
 [HttpGet("{id:guid}/events/{eventId:guid}/proof"),Authorize(Roles=WmsRoles.Write)]public async Task<IActionResult> Proof(Guid id,Guid eventId){var ev=await db.RefundEvents.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==eventId&&x.OutcomeId==id);return ev?.EvidenceContent is null?NotFound():File(ev.EvidenceContent,ev.EvidenceType!,ev.EvidenceName!);}
 [HttpGet("{id:guid}/events/{eventId:guid}/raw"),Authorize(Roles=WmsRoles.Write)]public async Task<IActionResult> Raw(Guid id,Guid eventId){var ev=await db.RefundEvents.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==eventId&&x.OutcomeId==id);return ev is null?NotFound():File(Encoding.UTF8.GetBytes(ev.RawJson),"application/json",$"refund-event-{eventId}.json");}
}
[ApiController,Route("internal/contracts/H12/events")]
public sealed class RefundH12Controller(WmsService service,IConfiguration config,WmsDbContext db):ControllerBase
{
 [HttpPost]public async Task<IActionResult> Receive(RefundEnvelope input){var token=config["RefundIntegration:InboundToken"];var warehouse=config["RefundIntegration:WarehouseId"];var legal=config["RefundIntegration:LegalEntityId"];var header=Request.Headers.Authorization.ToString();if(string.IsNullOrWhiteSpace(token)||string.IsNullOrWhiteSpace(warehouse)||string.IsNullOrWhiteSpace(legal)||!header.StartsWith("Bearer ",StringComparison.OrdinalIgnoreCase)||!CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(header[7..])),SHA256.HashData(Encoding.UTF8.GetBytes(token))))return Unauthorized();
 if(input.Source!=(config["RefundIntegration:Source"]??"FIN")||input.LegalEntityId!=legal)return Forbid();var shops=config.GetSection("RefundIntegration:Shops").Get<string[]>();if(shops is {Length:>0}&&!shops.Contains(input.Data.ShopId))return StatusCode(403);
 HttpContext.Items["wms.integration.warehouse"]=warehouse;HttpContext.User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name,"refund-integration")],"RefundIntegration"));
 try{var result=await service.RecordH12Async(input);var received=await db.RefundEvents.Where(x=>x.Id==result.EventId).Select(x=>x.ReceivedAt).SingleAsync();return Ok(new{messageId=input.MessageId,contractId="H12",schemaVersion=2,correlationId=input.CorrelationId,processedAt=received.UtcDateTime.ToString("O"),outcome="ACCEPTED",data=new{postingRef="WMS-PROJECTION:"+result.EventId}});}catch(InvalidOperationException e){return Conflict(new{error=e.Message});}catch(DbUpdateException){return Conflict(new{error="Concurrent source update; retry the same message."});}}
}
