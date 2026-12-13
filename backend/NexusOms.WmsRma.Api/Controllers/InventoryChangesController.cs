using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Security;
using NexusOms.WmsRma.Api.Services;
namespace NexusOms.WmsRma.Api.Controllers;
[ApiController,Authorize,ServiceFilter(typeof(WmsCsrfFilter)),Route("api/wms/inventory/changes")]
public sealed class InventoryChangesController(WmsDbContext db,WmsService service):ControllerBase
{
    [HttpGet] public async Task<IActionResult> List() => Ok((await db.InventoryChanges.AsNoTracking().Select(x=>new{x.Id,x.WarehouseId,x.RequestId,x.Sku,x.Location,x.Kind,x.Amount,x.ExpectedOnHand,x.Reason,x.ProposedBy,x.Status,x.Version,x.CreatedAt,x.ReviewedBy,x.ReviewReason,x.ReviewedAt,x.MovementId,x.CorrectionOfMovementId,x.EvidenceFileName,x.EvidenceContentType,x.EvidenceSha256,evidenceSize=x.EvidenceContent==null?0:x.EvidenceContent.Length}).ToListAsync()).OrderByDescending(x=>x.CreatedAt));
    [HttpGet("{id:guid}/evidence")]
    public async Task<IActionResult> Evidence(Guid id)
    {
        var item=await db.InventoryChanges.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id);
        return item?.EvidenceContent is not {Length:>0}?NotFound():File(item.EvidenceContent,item.EvidenceContentType!,item.EvidenceFileName!);
    }
    [HttpPost("corrections"),Authorize(Roles=WmsRoles.Write)]
    public async Task<IActionResult> Correct(InventoryCorrection input)
    {
        try { return Accepted(await service.ProposeInventoryChangeAsync("Correction","",null,0,input.Reason,input.RequestId,input.MovementId,input.EvidenceFileName,input.EvidenceBase64)); }
        catch(InvalidOperationException error){return Conflict(new {error=error.Message});}
        catch(DbUpdateException){return Conflict(new {error="Bút toán đã có đề nghị bù hoặc dữ liệu thay đổi đồng thời. Tải lại và kiểm tra."});}
    }
    [HttpPost("{id:guid}/review"),Authorize(Roles=WmsRoles.Supervisor)]
    public async Task<IActionResult> Review(Guid id,InventoryReview input)
    {
        try { var item=await service.ReviewInventoryChangeAsync(id,input.ExpectedVersion,input.Approve,input.Reason);return item is null?NotFound():Ok(item); }
        catch(InvalidOperationException error){return Conflict(new {error=error.Message});}
        catch(DbUpdateException){return Conflict(new {error="Dữ liệu thay đổi đồng thời. Tải lại trước khi thử lại."});}
    }
}
public sealed record InventoryReview(int ExpectedVersion,bool Approve,string Reason);

public sealed record InventoryCorrection(Guid MovementId,Guid RequestId,string Reason,string? EvidenceFileName=null,string? EvidenceBase64=null);
