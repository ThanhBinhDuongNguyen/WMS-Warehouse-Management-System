using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Contracts;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Domain;
using Prototype.Access;
namespace NexusOms.WmsRma.Api.Security;
public sealed class AccountWorkAccessFilter(WmsDbContext db,AccessDirectory directory):IAsyncActionFilter
{
 public async Task OnActionExecutionAsync(ActionExecutingContext context,ActionExecutionDelegate next){
  var http=context.HttpContext;
  if(http.User.HasClaim(x=>x.Type=="access_account")&&http.Request.Path.StartsWithSegments("/api/wms/work-orders")){
   WorkKind? kind=context.ActionArguments.Values.OfType<CreateWorkOrderRequest>().Select(x=>(WorkKind?)x.Kind).FirstOrDefault();
   var workId=context.RouteData.Values.GetValueOrDefault("workOrderId")??context.RouteData.Values.GetValueOrDefault("workId")??context.RouteData.Values.GetValueOrDefault("id");
   if(Guid.TryParse(workId?.ToString(),out var id)){kind=await db.WorkOrders.AsNoTracking().Where(x=>x.Id==id).Select(x=>(WorkKind?)x.Kind).SingleOrDefaultAsync();if(kind is null){context.Result=new NotFoundResult();return;}}
   if(kind is not null){var screen=kind==WorkKind.Receipt?"receipts":kind==WorkKind.Delivery?"deliveries":"rma";var write=http.Request.Method is not("GET" or "HEAD" or "OPTIONS");if(!directory.Can(http.User,screen,write)){context.Result=new ObjectResult(new{code="ACCESS_DENIED",message="Không được cấp quyền cho loại phiếu này."}){StatusCode=403};return;}}
  }
  await next();
 }
}
