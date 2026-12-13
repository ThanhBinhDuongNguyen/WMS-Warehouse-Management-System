using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Contracts;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Domain;
using NexusOms.WmsRma.Api.Services;
using NexusOms.WmsRma.Api.Security;

namespace NexusOms.WmsRma.Api.Controllers;

[ApiController]
[Authorize]
[ServiceFilter(typeof(WmsCsrfFilter))]
[Route("api/wms")]
public class WmsController(WmsDbContext db, WmsService service) : ControllerBase
{
    [HttpGet("work-orders")] public async Task<ActionResult<IEnumerable<WorkOrderResponse>>> List([FromQuery] WorkKind? kind) { var rows = await db.WorkOrders.AsNoTracking().Include(x=>x.Inspection).Where(x => kind == null || x.Kind == kind).ToListAsync(); return Ok(rows.OrderByDescending(x => x.UpdatedAt).Select(ToResponse)); }
    [HttpGet("work-orders/{id:guid}")] public async Task<ActionResult<WorkOrderResponse>> Get(Guid id) { var item = await db.WorkOrders.AsNoTracking().Include(x=>x.Inspection).SingleOrDefaultAsync(x => x.Id == id); return item is null ? NotFound() : Ok(ToResponse(item)); }
    [Authorize(Roles = WmsRoles.Write)]
    [HttpPost("work-orders")] public async Task<ActionResult<WorkOrderResponse>> Create(CreateWorkOrderRequest request) { try { var item = await service.CreateAsync(request); return CreatedAtAction(nameof(Get), new { id = item.Id }, ToResponse(item)); } catch (InvalidOperationException error) { return BadRequest(new { error = error.Message }); } catch(DbUpdateException) { return Conflict(new {error="Dữ liệu kho đã thay đổi đồng thời. Tải lại và kiểm tra trước khi thử lại."}); } }
    [Authorize(Roles = WmsRoles.Write)]
    [HttpPut("work-orders/{id:guid}")] public async Task<ActionResult<WorkOrderResponse>> Update(Guid id, UpdateWorkOrderRequest request) { try { var item = await service.UpdateAsync(id, request); return item is null ? NotFound() : Ok(ToResponse(item)); } catch (InvalidOperationException error) { return BadRequest(new { error = error.Message }); } catch(DbUpdateException) { return Conflict(new {error="Dữ liệu kho đã thay đổi đồng thời. Tải lại và kiểm tra trước khi thử lại."}); } }
    [Authorize(Roles = WmsRoles.Write)]
    [HttpPost("work-orders/{id:guid}/scan")] public async Task<ActionResult<WorkOrderResponse>> Scan(Guid id, ScanRequest request) { try { var item = await service.VerifyScanAsync(id, request.Code, request.Location); return item is null ? NotFound() : Ok(ToResponse(item)); } catch (InvalidOperationException error) { return BadRequest(new { error = error.Message }); } catch(DbUpdateException) { return Conflict(new {error="Dữ liệu kho đã thay đổi đồng thời. Tải lại và kiểm tra trước khi thử lại."}); } }
    [Authorize(Roles = WmsRoles.Write)]
    [HttpPost("work-orders/{id:guid}/transition")] public async Task<ActionResult<WorkOrderResponse>> Transition(Guid id, TransitionRequest request) { try { var item = await service.TransitionAsync(id, request); return item is null ? NotFound() : Ok(ToResponse(item)); } catch (InvalidOperationException error) { return BadRequest(new { error = error.Message }); } catch(DbUpdateException) { return Conflict(new {error="Dữ liệu kho đã thay đổi đồng thời. Tải lại và kiểm tra trước khi thử lại."}); } }
    [HttpGet("inventory")] public Task<List<InventoryResponse>> Inventory() => service.InventoryAsync();
    [HttpGet("stock-movements")] public async Task<IActionResult> Movements() { var rows = await db.StockMovements.AsNoTracking().ToListAsync(); return Ok(rows.OrderByDescending(x => x.CreatedAt)); }
    [HttpGet("inventory/{sku}/movements")] public async Task<IActionResult> Ledger(string sku) { var rows = await db.StockMovements.AsNoTracking().Where(x => x.Sku == sku).ToListAsync(); return Ok(rows.OrderByDescending(x => x.CreatedAt)); }
    [Authorize(Roles = WmsRoles.Write)]
    [HttpPost("inventory/adjustments")] public async Task<IActionResult> Adjust(AdjustmentRequest request) { try { return Accepted(await service.ProposeInventoryChangeAsync("Adjustment",request.Sku,request.Location,request.Quantity,request.Reason,request.RequestId,evidenceFileName:request.EvidenceFileName,evidenceBase64:request.EvidenceBase64)); } catch(InvalidOperationException error) { return Conflict(new {error=error.Message}); } catch(DbUpdateException) { return Conflict(new {error="Yêu cầu đã được ghi hoặc thay đổi đồng thời. Tải lại trước khi thử lại cùng request ID."}); } }
    [Authorize(Roles = WmsRoles.Write)]
    [HttpPost("inventory/counts")] public async Task<IActionResult> Count(CountRequest request) { try { return Accepted(await service.ProposeInventoryChangeAsync("Count",request.Sku,request.Location,request.Counted,request.Reason,request.RequestId,evidenceFileName:request.EvidenceFileName,evidenceBase64:request.EvidenceBase64)); } catch(InvalidOperationException error) { return Conflict(new {error=error.Message}); } catch(DbUpdateException) { return Conflict(new {error="Yêu cầu đã được ghi hoặc thay đổi đồng thời. Tải lại trước khi thử lại cùng request ID."}); } }
    [Authorize(Roles = WmsRoles.Supervisor)]
    [HttpPost("inventory/transfers")] public async Task<IActionResult> Transfer(TransferRequest request) => await Execute(() => service.TransferAsync(request));
    [HttpGet("replenishments")] public async Task<IActionResult> Replenishments() { var rows = await db.ReplenishmentRequests.AsNoTracking().ToListAsync(); var receipts = await db.WorkOrders.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Code); return Ok(rows.OrderByDescending(x => x.CreatedAt).Select(x => new ReplenishmentResponse(x.Id, x.Sku, x.Location, x.Quantity, x.Status, x.RequestedBy, x.CreatedAt, x.ReceiptWorkOrderId, x.ReceiptWorkOrderId is Guid id && receipts.TryGetValue(id, out var code) ? code : null))); }
    [Authorize(Roles = WmsRoles.Write)]
    [HttpPost("replenishments")] public async Task<ActionResult<ReplenishmentResponse>> CreateReplenishment(CreateReplenishmentRequest request) { try { var item = await service.CreateReplenishmentAsync(request); return Ok(new ReplenishmentResponse(item.Id, item.Sku, item.Location, item.Quantity, item.Status, item.RequestedBy, item.CreatedAt, null, null)); } catch (InvalidOperationException error) { return BadRequest(new { error = error.Message }); } catch(DbUpdateException) { return Conflict(new {error="Dữ liệu kho đã thay đổi đồng thời. Tải lại và kiểm tra trước khi thử lại."}); } }
    [Authorize(Roles = WmsRoles.Write)]
    [HttpPost("replenishments/plan")]
    public async Task<ActionResult<ReplenishmentPlan>> PlanReplenishment(ReplenishmentPlanRequest request)
    {
        try { return Ok(await service.PlanReplenishmentAsync(request)); }
        catch (InvalidOperationException error) { return BadRequest(new { error = error.Message }); }
    }
    [Authorize(Roles = WmsRoles.Supervisor)]
    [HttpPost("replenishments/{id:guid}/submit")] public async Task<IActionResult> SubmitReplenishment(Guid id) => await ReplenishmentAction(() => service.SubmitReplenishmentAsync(id));
    [Authorize(Roles = WmsRoles.Supervisor)]
    [HttpPost("replenishments/{id:guid}/cancel")] public async Task<IActionResult> CancelReplenishment(Guid id) => await ReplenishmentAction(() => service.CancelReplenishmentAsync(id));
    [HttpGet("policy")] public async Task<IActionResult> GetPolicy() => Ok(new { safetyBuffer = await service.SafetyBufferAsync(), receiptCountTolerance = await service.ReceiptToleranceAsync() });
    [Authorize(Roles = WmsRoles.Supervisor)]
    [HttpPut("policy")] public async Task<IActionResult> Policy(PolicyRequest request) => await Execute(() => service.UpdatePolicyAsync(request));
    [HttpGet("audit-events")] public async Task<IActionResult> Audit() { var rows = await db.AuditEvents.AsNoTracking().ToListAsync(); return Ok(rows.OrderByDescending(x => x.CreatedAt).Take(100)); }
    private async Task<IActionResult> Execute(Func<Task> action) { try { await action(); return NoContent(); } catch (InvalidOperationException error) { return BadRequest(new { error = error.Message }); } catch(DbUpdateException) { return Conflict(new {error="Dữ liệu kho đã thay đổi đồng thời. Tải lại và kiểm tra trước khi thử lại."}); } }
    private async Task<IActionResult> ReplenishmentAction(Func<Task<ReplenishmentRequest?>> action) { try { var item = await action(); return item is null ? NotFound() : NoContent(); } catch (InvalidOperationException error) { return BadRequest(new { error = error.Message }); } catch(DbUpdateException) { return Conflict(new {error="Dữ liệu kho đã thay đổi đồng thời. Tải lại và kiểm tra trước khi thử lại."}); } }
    private static WorkOrderResponse ToResponse(WorkOrder x) => new(x.Id, x.Code, x.Kind, x.Status, x.Partner, x.Reference, x.Owner, x.Location, x.Sku, x.Kind==WorkKind.Receipt && x.Inspection is null && x.Status is WorkStatus.Scheduled or WorkStatus.QcPending ? null : x.Quantity, x.Serial, x.Kind==WorkKind.Receipt && x.Inspection is null ? null : x.Note, x.ReturnReason, x.Disposition, x.ScanVerified, x.UpdatedAt,
        x.ProcurementPlanId is not null, x.ProcurementSerialRequired, x.ProcurementQcDelivery,x.SerialRequired||x.ProcurementSerialRequired,System.Text.Json.JsonSerializer.Deserialize<string[]>(x.ScannedSerialsJson)?.Length??0,x.SerialIssue,x.Kind==WorkKind.Rma?x.RmaClosureId is not null:x.StockPosted||x.Status is WorkStatus.PutAway or WorkStatus.HandedOver or WorkStatus.Cancelled,x.CreatedBy,x.ReceivedBy,x.QcBy);
}
