using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Domain;
using NexusOms.WmsRma.Api.Security;
using NexusOms.WmsRma.Api.Services;
namespace NexusOms.WmsRma.Api.Controllers;
[ApiController,Authorize,ServiceFilter(typeof(WmsCsrfFilter)),Route("api/wms/cases")]
public sealed class WmsCasesController(WmsDbContext db):ControllerBase
{
 string Actor=>User.Identity!.Name!;
 bool ValidOwner(string owner)=>HttpContext.RequestServices.GetRequiredService<WmsUsers>().All.Any(x=>x.Username==owner&&x.WarehouseId==db.CurrentWarehouse&&x.Role!=WmsRoles.Viewer);
 [HttpGet("owners")]public IActionResult Owners()=>Ok(HttpContext.RequestServices.GetRequiredService<WmsUsers>().All.Where(x=>x.WarehouseId==db.CurrentWarehouse&&x.Role!=WmsRoles.Viewer).Select(x=>new{x.Username,x.DisplayName}));
 [HttpGet]public async Task<IActionResult> List()=>Ok((await db.Cases.AsNoTracking().ToListAsync()).OrderByDescending(x=>x.CreatedAt));
 [HttpGet("{id:guid}")]public async Task<IActionResult> Get(Guid id)
 {
  var item=await db.Cases.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id);if(item is null)return NotFound();
  var activities=await db.CaseActivities.AsNoTracking().Where(x=>x.CaseId==id).Select(x=>new{x.Id,x.Action,x.Actor,x.Note,x.Outcome,x.EvidenceName,x.EvidenceType,x.EvidenceHash,x.CreatedAt}).ToListAsync();return Ok(new{item,activities=activities.OrderBy(x=>x.CreatedAt)});
 }
 [HttpPost,Authorize(Roles=WmsRoles.Write),RequestSizeLimit(8*1024*1024)]public async Task<IActionResult> Create(CreateWmsCase input)
 {
  if(input.RequestId==Guid.Empty||string.IsNullOrWhiteSpace(input.Title)||input.Title.Length>200||string.IsNullOrWhiteSpace(input.Reason)||input.Reason.Length>2000||!ValidOwner(input.Owner)||input.DueAt.Year is <2000 or >2100)return BadRequest(new{error="Cần tiêu đề/lý do, người xử lý thuộc kho, hạn xử lý và request ID hợp lệ."});
  var hash=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));await using var tx=await db.Database.BeginTransactionAsync();
  var replay=await db.Cases.SingleOrDefaultAsync(x=>x.RequestId==input.RequestId);if(replay is not null)return replay.PayloadHash==hash&&replay.CreatedBy==Actor?Ok(replay):Conflict(new{error="Request ID đã có hồ sơ khác."});
  if(input.WorkOrderId is Guid work&&!await db.WorkOrders.AnyAsync(x=>x.Id==work))return NotFound();
  try
  {
   var proof=EvidenceFiles.Decode(input.EvidenceFileName,input.EvidenceBase64);var item=new WmsCase{Title=input.Title.Trim(),Reason=input.Reason.Trim(),Owner=input.Owner,DueAt=input.DueAt,WorkOrderId=input.WorkOrderId,CreatedBy=Actor,RequestId=input.RequestId,PayloadHash=hash};db.Cases.Add(item);
   db.CaseActivities.Add(new WmsCaseActivity{CaseId=item.Id,Action="Created",Actor=Actor,Note=item.Reason,EvidenceName=proof.Name,EvidenceType=proof.Type,EvidenceHash=proof.Hash,EvidenceContent=proof.Content});db.AuditEvents.Add(new AuditEvent{Actor=Actor,Action="Exception created",Detail=JsonSerializer.Serialize(new{item.Id,item.Title,item.Owner,item.DueAt,item.WorkOrderId,proof.Hash})});await db.SaveChangesAsync();await tx.CommitAsync();return Created($"/api/wms/cases/{item.Id}",item);
  }
  catch(InvalidOperationException e){return BadRequest(new{error=e.Message});}catch(DbUpdateException){return Conflict(new{error="Hồ sơ đã được ghi đồng thời; tải lại lịch sử trước khi thử lại cùng request ID."});}
 }
 [HttpPost("{id:guid}/transition"),Authorize(Roles=WmsRoles.Write),RequestSizeLimit(8*1024*1024)]public async Task<IActionResult> Transition(Guid id,CaseTransition input)
 {
  if(input.RequestId==Guid.Empty||string.IsNullOrWhiteSpace(input.Note)||input.Note.Length>2000||input.Action is not ("Assign" or "Investigating" or "WaitingExternal" or "Resolved" or "Close" or "Reopen"))return BadRequest(new{error="Cần hành động, ghi chú và request ID hợp lệ."});
  await using var tx=await db.Database.BeginTransactionAsync();var item=await db.Cases.SingleOrDefaultAsync(x=>x.Id==id);if(item is null)return NotFound();var hash=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
  var replay=await db.CaseActivities.SingleOrDefaultAsync(x=>x.CaseId==id&&x.RequestId==input.RequestId);if(replay is not null)return replay.PayloadHash==hash&&replay.Actor==Actor?Ok(item):Conflict(new{error="Request ID đã có nội dung khác."});
  if(item.Version!=input.ExpectedVersion)return Conflict(new{error="Hồ sơ đã đổi phiên bản. Tải lại trước khi thao tác."});
  if(!User.IsInRole(WmsRoles.Supervisor)&&item.Owner!=Actor&&item.CreatedBy!=Actor)return Forbid();
  if(item.Status=="Closed"&&input.Action!="Reopen"||item.Status!="Closed"&&input.Action=="Reopen")return Conflict(new{error="Trạng thái hiện tại không cho phép hành động này."});
  if(input.Action is "Close" or "Reopen"&&(!User.IsInRole(WmsRoles.Supervisor)||Actor==item.Owner||Actor==item.CreatedBy))return Conflict(new{error="Đóng/mở lại cần giám sát độc lập với người lập và người xử lý."});
  try
  {
   (string Name,string Type,byte[] Content,string Hash)? proof=null;if(input.EvidenceBase64 is not null||input.EvidenceFileName is not null)proof=EvidenceFiles.Decode(input.EvidenceFileName,input.EvidenceBase64);
   if(input.Action is "Resolved" or "Close")
   {
    if(proof is null||input.Outcome is not ("PhysicalCompleted" or "ApprovedException"))return Conflict(new{error="Gửi ticket chưa phải kết quả. Cần chứng từ và kết quả được kiểm chứng hoặc quyết định ngoại lệ có phê duyệt."});
    if(input.Outcome=="PhysicalCompleted"&&(item.WorkOrderId is not Guid workId||!await db.WorkOrders.AnyAsync(x=>x.Id==workId&&(x.Status==WorkStatus.PutAway||x.Status==WorkStatus.HandedOver||x.Status==WorkStatus.Restocked||x.Status==WorkStatus.Disposed||x.Status==WorkStatus.Cancelled))))return Conflict(new{error="Chứng từ vật lý liên kết chưa hoàn tất; giữ chờ phản hồi/điều tra."});
    if(input.Outcome=="ApprovedException"&&(!User.IsInRole(WmsRoles.Supervisor)||Actor==item.Owner||Actor==item.CreatedBy))return Conflict(new{error="Quyết định ngoại lệ cần giám sát độc lập và bằng chứng."});
   }
   if(input.Action=="Assign"){if(!ValidOwner(input.Owner??""))return BadRequest(new{error="Người xử lý phải thuộc kho và có quyền vận hành."});item.Owner=input.Owner!;if(input.DueAt is DateTimeOffset due){if(due.Year is <2000 or >2100)return BadRequest();item.DueAt=due;}}
   else item.Status=input.Action switch{"Close"=>"Closed","Reopen"=>"Investigating",_=>input.Action};
   item.Version++;db.CaseActivities.Add(new WmsCaseActivity{CaseId=id,Action=input.Action,Actor=Actor,Note=input.Note.Trim(),Outcome=input.Outcome,RequestId=input.RequestId,PayloadHash=hash,EvidenceName=proof?.Name,EvidenceType=proof?.Type,EvidenceHash=proof?.Hash,EvidenceContent=proof?.Content});db.AuditEvents.Add(new AuditEvent{Actor=Actor,Action="Exception transitioned",Detail=JsonSerializer.Serialize(new{item.Id,input.Action,item.Status,item.Version,item.Owner,input.Outcome,evidence=proof?.Hash})});await db.SaveChangesAsync();await tx.CommitAsync();return Ok(item);
  }
  catch(InvalidOperationException e){return BadRequest(new{error=e.Message});}catch(DbUpdateException){return Conflict(new{error="Hồ sơ đã thay đổi đồng thời; tải lại trước khi thử lại."});}
 }
 [HttpGet("{id:guid}/activities/{activityId:guid}/evidence")]public async Task<IActionResult> Evidence(Guid id,Guid activityId)
 {
  if(!await db.Cases.AnyAsync(x=>x.Id==id))return NotFound();var activity=await db.CaseActivities.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==activityId&&x.CaseId==id);return activity?.EvidenceContent is not {Length:>0}?NotFound():File(activity.EvidenceContent,activity.EvidenceType!,activity.EvidenceName!);
 }
}
public sealed record CreateWmsCase(string Title,string Reason,string Owner,DateTimeOffset DueAt,Guid? WorkOrderId,Guid RequestId,string? EvidenceFileName,string? EvidenceBase64);
public sealed record CaseTransition(int ExpectedVersion,string Action,string Note,Guid RequestId,string? Outcome=null,string? Owner=null,DateTimeOffset? DueAt=null,string? EvidenceFileName=null,string? EvidenceBase64=null);
