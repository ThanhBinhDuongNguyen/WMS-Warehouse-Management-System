using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Services;
namespace NexusOms.WmsRma.Api.Controllers;
[ApiController,Authorize,Route("api/wms")]
public sealed class SerialsController(WmsDbContext db,WmsService service):ControllerBase
{
    [HttpGet("serials")]public async Task<IActionResult> List(string sku,string? location)=>Ok(await db.SerialStocks.AsNoTracking().Where(x=>x.Sku==sku&&(location==null||x.Location==location)).OrderBy(x=>x.SerialKey).Take(500).ToListAsync());
    [HttpGet("work-orders/{id:guid}/serial-history")]public async Task<IActionResult> History(Guid id)
    {
        var work=await db.WorkOrders.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id);if(work is null)return NotFound();
        var keys=WmsService.SerialKeys(work.Serial);var history=await db.SerialTraces.AsNoTracking().Where(x=>keys.Contains(x.SerialKey)).ToListAsync();
        return Ok(new{required=work.SerialRequired||work.ProcurementSerialRequired||await service.SerialSkuAsync(work.Sku),issue=work.SerialIssue,serials=keys,scanned=JsonSerializer.Deserialize<string[]>(work.ScannedSerialsJson),units=await db.SerialStocks.AsNoTracking().Where(x=>keys.Contains(x.SerialKey)).ToListAsync(),history=history.OrderBy(x=>x.At)});
    }
}
