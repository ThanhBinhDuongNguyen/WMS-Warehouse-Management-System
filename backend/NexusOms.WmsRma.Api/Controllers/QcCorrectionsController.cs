using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Domain;
using NexusOms.WmsRma.Api.Security;
using NexusOms.WmsRma.Api.Services;
namespace NexusOms.WmsRma.Api.Controllers;
[ApiController,Authorize,ServiceFilter(typeof(WmsCsrfFilter)),Route("api/wms/work-orders/{workId:guid}/qc-corrections")]
public sealed class QcCorrectionsController(WmsDbContext db,WmsService service):ControllerBase
{
    [HttpGet]public async Task<IActionResult> List(Guid workId)
    {
        var work=await db.WorkOrders.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==workId&&x.Kind==WorkKind.Rma);if(work is null)return NotFound();
        var items=await db.QcCorrections.AsNoTracking().Where(x=>x.WorkOrderId==workId).ToListAsync();
        return Ok(new{work=new{work.UpdatedAt,work.Status,work.CreatedBy,work.ReceivedBy,work.QcBy,canPropose=work.Status is WorkStatus.QcAccepted or WorkStatus.QcHold or WorkStatus.Restocked},items=items.OrderByDescending(x=>x.CreatedAt)});
    }
    [HttpPost,Authorize(Roles=WmsRoles.Write)]public async Task<IActionResult> Propose(Guid workId,QcCorrectionInput input)
    {
        try{return Accepted(await service.ProposeQcCorrectionAsync(workId,input));}catch(InvalidOperationException e){return Conflict(new{error=e.Message});}catch(DbUpdateException){return Conflict(new{error="Hồ sơ đã có đề nghị hoặc thay đổi đồng thời; tải lại và kiểm tra request ID."});}
    }
    [HttpPost("{id:guid}/review"),Authorize(Roles=WmsRoles.Supervisor)]public async Task<IActionResult> Review(Guid workId,Guid id,QcReview input)
    {
        try{var item=await service.ReviewQcCorrectionAsync(workId,id,input.ExpectedVersion,input.Approve,input.Reason);return item is null?NotFound():Ok(item);}catch(InvalidOperationException e){return Conflict(new{error=e.Message});}catch(DbUpdateException){return Conflict(new{error="Dữ liệu đã thay đổi đồng thời; tải lại để kiểm tra."});}
    }
}
public sealed record QcReview(int ExpectedVersion,bool Approve,string Reason);
