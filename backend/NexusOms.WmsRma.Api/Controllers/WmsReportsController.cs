using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NexusOms.WmsRma.Api.Security;
using NexusOms.WmsRma.Api.Services;
namespace NexusOms.WmsRma.Api.Controllers;
[ApiController,Authorize(Roles=WmsRoles.Write),Route("api/wms/reports")]
public sealed class WmsReportsController(WmsService service):ControllerBase
{
 [HttpGet("inventory")]public async Task<IActionResult> Inventory()
 {
  var rows=await service.InventoryAsync();var csv="SKU,Sản phẩm,Vị trí,On hand,Reserved,Quarantine,ATP,Reorder\n"+string.Join("\n",rows.Select(x=>string.Join(",",new[]{WmsService.CsvCell(x.Sku),WmsService.CsvCell(x.Product),WmsService.CsvCell(x.Location),x.OnHand.ToString(CultureInfo.InvariantCulture),x.Reserved.ToString(CultureInfo.InvariantCulture),x.Quarantine.ToString(CultureInfo.InvariantCulture),x.Atp.ToString(CultureInfo.InvariantCulture),x.ReorderLevel.ToString(CultureInfo.InvariantCulture)})));
  return File(Encoding.UTF8.GetBytes("\uFEFF"+csv),"text/csv; charset=utf-8","wms-inventory-report.csv");
 }
}
