using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Domain;
using NexusOms.WmsRma.Api.Security;
using NexusOms.WmsRma.Api.Services;
namespace NexusOms.WmsRma.Api.Controllers;
[ApiController,Authorize,ServiceFilter(typeof(WmsCsrfFilter)),Route("api/wms/imports")]
public sealed class OperationalImportsController(WmsDbContext db,WmsService service):ControllerBase
{
 [HttpGet]public async Task<IActionResult> List()=>Ok((await db.ImportBatches.AsNoTracking().Select(x=>new{x.Id,x.Dataset,x.FileName,x.Checksum,x.Status,x.Version,x.MappingVersion,x.CreatedBy,x.CreatedAt,x.CommittedAt}).ToListAsync()).OrderByDescending(x=>x.CreatedAt).Take(100));
 [HttpGet("{id:guid}")]public async Task<IActionResult> Get(Guid id)
 {
  var batch=await db.ImportBatches.AsNoTracking().Where(x=>x.Id==id).Select(x=>new WmsImportBatch{Id=x.Id,Dataset=x.Dataset,FileName=x.FileName,Checksum=x.Checksum,Status=x.Status,Version=x.Version,MappingVersion=x.MappingVersion,CreatedBy=x.CreatedBy,CreatedAt=x.CreatedAt,CommittedAt=x.CommittedAt,RowsJson=x.RowsJson,RawContent=Array.Empty<byte>()}).SingleOrDefaultAsync();
  return batch is null?NotFound():Ok(WmsService.ImportView(batch));
 }
 [HttpGet("template"),Authorize(Roles=WmsRoles.Write)]public IActionResult Template([FromQuery]string dataset)
 {
  if(!WmsService.IsDataset(dataset))return BadRequest();if(dataset=="Catalog"&&!User.IsInRole(WmsRoles.Supervisor))return Forbid();
  var csv=dataset=="Catalog"?"sourceId,sku,product,uom,serialRequired,expectedVersion\nPIM-DEMO-NEW,DEMO-NEW,Demo catalog item,EA,false,0\n":"sourceId,partner,reference,location,sku,quantity,owner,serialRequired,serial,note,returnReason\nWMS-DEMO-NEW,Demo partner,DEMO-ORDER,A-01-02,NXS-EAR-001,1,,false,,Demo source,\n";
  return File(Encoding.UTF8.GetBytes("\uFEFF"+csv),"text/csv; charset=utf-8","wms-"+dataset+"-template.csv");
 }
 [HttpPost("preview"),Authorize(Roles=WmsRoles.Write),RequestSizeLimit(6*1024*1024)]public async Task<IActionResult> Preview([FromForm]string dataset,[FromForm]IFormFile file)
 {
  if(dataset=="Catalog"&&!User.IsInRole(WmsRoles.Supervisor))return Forbid();
  if(file.Length is <=0 or >5*1024*1024)return BadRequest(new{error="CSV phải không rỗng và tối đa 5 MB."});
  await using var input=file.OpenReadStream();using var output=new MemoryStream();var buffer=new byte[81920];int read;while((read=await input.ReadAsync(buffer))>0){if(output.Length+read>5*1024*1024)return BadRequest(new{error="CSV vượt 5 MB."});output.Write(buffer,0,read);}
  try{return Ok(WmsService.ImportView(await service.PreviewImportAsync(dataset,file.FileName,output.ToArray())));}catch(Exception e)when(e is InvalidOperationException or MalformedLineException){return BadRequest(new{error=e is MalformedLineException?"CSV sai cấu trúc dấu nháy/header.":e.Message});}catch(DbUpdateException){return Conflict(new{error="Preview đã được tạo đồng thời; tải lại lịch sử batch."});}
 }
 [HttpPost("{id:guid}/commit"),Authorize(Roles=WmsRoles.Write)]public async Task<IActionResult> Commit(Guid id,ImportCommit input)
 {
  var dataset=await db.ImportBatches.Where(x=>x.Id==id).Select(x=>x.Dataset).SingleOrDefaultAsync();if(dataset is null)return NotFound();if(dataset=="Catalog"&&!User.IsInRole(WmsRoles.Supervisor))return Forbid();
  try{var batch=await service.CommitImportAsync(id,input.ExpectedVersion);return batch is null?NotFound():Ok(WmsService.ImportView(batch));}catch(InvalidOperationException e){return Conflict(new{error=e.Message});}catch(DbUpdateException){return Conflict(new{error="Batch hoặc dữ liệu đã đổi đồng thời; tải lại và commit lại cùng batch."});}
 }
 [HttpGet("{id:guid}/raw"),Authorize(Roles=WmsRoles.Write)]public async Task<IActionResult> Raw(Guid id){var batch=await db.ImportBatches.AsNoTracking().Where(x=>x.Id==id).Select(x=>new{x.RawContent,x.FileName}).SingleOrDefaultAsync();return batch is null?NotFound():File(batch.RawContent,"text/csv; charset=utf-8",batch.FileName);}
 [HttpGet("{id:guid}/errors"),Authorize(Roles=WmsRoles.Write)]public async Task<IActionResult> Errors(Guid id)
 {
  var json=await db.ImportBatches.AsNoTracking().Where(x=>x.Id==id).Select(x=>x.RowsJson).SingleOrDefaultAsync();if(json is null)return NotFound();var rows=JsonSerializer.Deserialize<List<ImportRow>>(json)!;
  var csv="line,sourceId,status,error,raw\n"+string.Join("\n",rows.Where(x=>x.Status=="Rejected").Select(x=>string.Join(",",new[]{x.Line.ToString(),WmsService.CsvCell(x.SourceId),WmsService.CsvCell(x.Status),WmsService.CsvCell(x.Error),WmsService.CsvCell(x.RawJson)})));
  return File(Encoding.UTF8.GetBytes("\uFEFF"+csv),"text/csv; charset=utf-8","wms-import-errors.csv");
 }
}
public sealed record ImportCommit(int ExpectedVersion);
