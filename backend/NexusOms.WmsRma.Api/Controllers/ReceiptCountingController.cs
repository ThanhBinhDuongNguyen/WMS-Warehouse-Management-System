using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Domain;
using NexusOms.WmsRma.Api.Security;
using NexusOms.WmsRma.Api.Services;
namespace NexusOms.WmsRma.Api.Controllers;
[ApiController,Authorize,ServiceFilter(typeof(WmsCsrfFilter)),Route("api/wms/work-orders/{id:guid}/receiving")]
public sealed class ReceiptCountingController(WmsDbContext db,WmsService service):ControllerBase
{
    [HttpGet] public async Task<IActionResult> Get(Guid id)
    {
        var work=await db.WorkOrders.AsNoTracking().Include(x=>x.Inspection).SingleOrDefaultAsync(x=>x.Id==id&&x.Kind==WorkKind.Receipt);if(work is null)return NotFound();
        return Ok(View(work.Inspection));
    }
    [HttpPost("counts"),Authorize(Roles=WmsRoles.Write)] public async Task<IActionResult> Count(Guid id,ReceiptCountInput input)
    {
        try{return Ok(View(await service.RecordReceiptCountAsync(id,input)));}catch(InvalidOperationException e){return Conflict(new{error=e.Message});}catch(DbUpdateException){return Conflict(new{error="Lượt đếm thay đổi đồng thời. Tải lại để kiểm tra."});}
    }
    [HttpPost("resolve-hold"),Authorize(Roles=WmsRoles.Supervisor)] public async Task<IActionResult> Resolve(Guid id,ReceiptHoldInput input)
    {
        try{return Ok(View(await service.ResolveReceiptHoldAsync(id,input.ExpectedVersion,input.EvidenceId,input.Reason)));}catch(InvalidOperationException e){return Conflict(new{error=e.Message});}catch(DbUpdateException){return Conflict(new{error="Hồ sơ thay đổi đồng thời. Tải lại."});}
    }
    [HttpPost("rejected-disposition"),Authorize(Roles=WmsRoles.Write)] public async Task<IActionResult> DisposeRejected(Guid id,ReceiptRejectedInput input)
    {
        try{return Ok(View(await service.DisposeReceiptRejectedAsync(id,input.ExpectedVersion,input.Disposition,input.EvidenceId,input.Reason)));}catch(InvalidOperationException e){return Conflict(new{error=e.Message});}catch(DbUpdateException){return Conflict(new{error="Hồ sơ đã thay đổi đồng thời. Tải lại trước khi xử lý."});}
    }
    private static object View(ReceiptInspection? item)=>new{rejectedQuantity=item?.RejectedQuantity,rejectedDisposition=item?.RejectedDisposition,rejectedDisposedBy=item?.RejectedDisposedBy,rejectedReason=item?.RejectedReason,canDisposeRejected=item is {PhysicalReceived:true,RejectedQuantity:>0,RejectedDisposition:null}&&item.WorkOrder.Status is WorkStatus.PutAway or WorkStatus.QcHold,createdBy=item?.WorkOrder.CreatedBy,qcBy=item?.WorkOrder.QcBy,physicalReceived=item?.PhysicalReceived??false,version=item?.Version??0,firstCount=item?.FirstCount,firstBy=item?.FirstBy,firstReason=item?.FirstReason,firstAt=item?.FirstAt,expectedQuantity=item?.ExpectedQuantity,tolerance=item?.Tolerance,secondCount=item?.SecondCount,secondBy=item?.SecondBy,secondReason=item?.SecondReason,secondAt=item?.SecondAt,recountRequired=item is not null&&Math.Abs((long)item.FirstCount-item.ExpectedQuantity)>item.Tolerance&&item.SecondCount is null,physicalHold=item is not null&&(!item.FirstSealIntact||item.SecondSealIntact is false)&&item.HoldResolvedBy is null,holdResolvedBy=item?.HoldResolvedBy,holdResolution=item?.HoldResolution};
}
public sealed record ReceiptHoldInput(int ExpectedVersion,Guid EvidenceId,string Reason);

public sealed record ReceiptRejectedInput(int ExpectedVersion,string Disposition,Guid EvidenceId,string Reason);
