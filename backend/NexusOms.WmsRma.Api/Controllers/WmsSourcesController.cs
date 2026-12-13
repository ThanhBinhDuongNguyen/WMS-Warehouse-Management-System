using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Security;
using NexusOms.WmsRma.Api.Services;
namespace NexusOms.WmsRma.Api.Controllers;
[ApiController,Authorize(Roles=WmsRoles.Supervisor),ServiceFilter(typeof(WmsCsrfFilter)),Route("api/wms/sources")]
public sealed class WmsSourcesController(WmsDbContext db,WmsService service):ControllerBase
{
 [HttpGet]public async Task<IActionResult> Status()
 {
  var result=new List<object>();foreach(var dataset in new[]{"ReceiptPlans","DeliveryPlans","ReturnPlans","Catalog","RefundResults"}){var source=await service.ReadAuthorityAsync(dataset);result.Add(new{source.Dataset,source.Mode,source.Frozen,source.Version,source.MappingVersion,source.Checkpoint,source.Sequence,connectedReady=service.ConnectedReady(dataset),canSwitch=dataset is "ReceiptPlans" or "DeliveryPlans" or "RefundResults",openWork=await service.OpenPlansAsync(dataset)});}return Ok(new{items=result,openCases=await db.Cases.CountAsync(x=>x.Status!="Closed")});
 }
 [HttpGet("changes")]public async Task<IActionResult> Changes()=>Ok((await db.SourceChanges.AsNoTracking().Select(x=>new{x.Id,x.Dataset,x.TargetMode,x.Status,x.Version,x.ProposedBy,x.ReviewedBy,x.Checkpoint,x.CreatedAt,x.ActivatedAt}).ToListAsync()).OrderByDescending(x=>x.CreatedAt));
 [HttpGet("changes/{id:guid}")]public async Task<IActionResult> Get(Guid id){var item=await db.SourceChanges.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id);return item is null?NotFound():Ok(WmsService.SourceChangeView(item));}
 [HttpGet("changes/{id:guid}/evidence")]public async Task<IActionResult> Evidence(Guid id){var item=await db.SourceChanges.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id);return item is null?NotFound():File(item.EvidenceContent,item.EvidenceType,item.EvidenceName);}
 [HttpPost("freeze"),RequestSizeLimit(8*1024*1024)]public Task<IActionResult> Freeze(SourceSwitchInput input)=>Execute(async()=>await service.FreezeSourceAsync(input));
 [HttpPost("changes/{id:guid}/reconcile")]public Task<IActionResult> Reconcile(Guid id,SourceReconcileInput input)=>Execute(()=>service.ReconcileSourceAsync(id,input));
 [HttpPost("changes/{id:guid}/review")]public Task<IActionResult> Review(Guid id,SourceReview input)=>Execute(()=>service.ReviewSourceAsync(id,input.ExpectedVersion,input.Approve,input.Reason));
 [HttpPost("changes/{id:guid}/activate")]public Task<IActionResult> Activate(Guid id,SourceVersion input)=>Execute(()=>service.ActivateSourceAsync(id,input.ExpectedVersion));
 [HttpPost("changes/{id:guid}/cancel")]public Task<IActionResult> Cancel(Guid id,SourceCancel input)=>Execute(()=>service.CancelSourceAsync(id,input.ExpectedVersion,input.Reason));
 async Task<IActionResult> Execute(Func<Task<NexusOms.WmsRma.Api.Domain.SourceChange?>> action)
 {
  try{var item=await action();return item is null?NotFound():Ok(WmsService.SourceChangeView(item));}catch(InvalidOperationException e){return Conflict(new{error=e.Message});}catch(DbUpdateException){return Conflict(new{error="Authority hoặc hồ sơ đã đổi đồng thời. Tải lại trước khi thử lại."});}
 }
}
public sealed record SourceReview(int ExpectedVersion,bool Approve,string Reason);
public sealed record SourceVersion(int ExpectedVersion);
public sealed record SourceCancel(int ExpectedVersion,string Reason);
