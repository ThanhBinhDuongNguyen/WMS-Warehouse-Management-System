using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Contracts;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Domain;

namespace NexusOms.WmsRma.Api.Services;

public class WmsService(WmsDbContext db)
{
    private const string Actor = "prototype-user";
    public static int Atp(InventoryBalance row, int safetyBuffer) => Math.Max(0, row.OnHand - row.Quarantine - row.Reserved - safetyBuffer);
    public async Task<List<InventoryResponse>> InventoryAsync() { var buffer = await BufferAsync(); return await db.InventoryBalances.OrderBy(x => x.Sku).Select(x => new InventoryResponse(x.Sku, x.Product, x.Location, x.OnHand, x.Reserved, x.Quarantine, Math.Max(0, x.OnHand - x.Quarantine - x.Reserved - buffer), x.ReorderLevel)).ToListAsync(); }
    public async Task<WorkOrder> CreateAsync(CreateWorkOrderRequest request)
    {
        if (request.Quantity <= 0) throw new InvalidOperationException("Số lượng phải lớn hơn 0.");
        var code = await NextCodeAsync(request.Kind); var status = request.Kind switch { WorkKind.Receipt => WorkStatus.Scheduled, WorkKind.Delivery => WorkStatus.Reserved, _ => WorkStatus.AwaitingReceipt };
        var item = new WorkOrder { Code = code, Kind = request.Kind, Status = status, Partner = request.Partner, Reference = request.Reference, Owner = request.Owner, Location = request.Location, Sku = request.Sku, Quantity = request.Quantity, Note = request.Note };
        db.WorkOrders.Add(item); await AuditAsync("Created", $"{code} được tạo."); await db.SaveChangesAsync(); return item;
    }
    public async Task<WorkOrder?> UpdateAsync(Guid id, UpdateWorkOrderRequest request)
    {
        var item = await db.WorkOrders.FindAsync(id); if (item is null) return null; EnsureEditable(item); if (request.Quantity <= 0) throw new InvalidOperationException("Số lượng phải lớn hơn 0.");
        if (item.ReplenishmentRequestId is not null && (request.Sku != item.Sku || request.Quantity != item.Quantity || request.Location != item.Location)) throw new InvalidOperationException("SKU, vị trí và số lượng phải khớp đề xuất bổ sung liên kết.");
        (item.Partner, item.Reference, item.Owner, item.Location, item.Sku, item.Quantity, item.Note, item.Serial, item.ReturnReason, item.UpdatedAt) = (request.Partner, request.Reference, request.Owner, request.Location, request.Sku, request.Quantity, request.Note, request.Serial, request.ReturnReason, DateTimeOffset.UtcNow);
        await AuditAsync("Updated", $"{item.Code} được cập nhật."); await db.SaveChangesAsync(); return item;
    }
    public async Task<WorkOrder?> VerifyScanAsync(Guid id, string code) { var item = await db.WorkOrders.FindAsync(id); if (item is null) return null; if (string.IsNullOrWhiteSpace(code)) throw new InvalidOperationException("Mã quét là bắt buộc."); item.ScanVerified = true; item.Serial = code; item.UpdatedAt = DateTimeOffset.UtcNow; await AuditAsync("Barcode scanned", $"{item.Code}: {code}"); await db.SaveChangesAsync(); return item; }
    public async Task<WorkOrder?> TransitionAsync(Guid id, TransitionRequest request)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var item = await db.WorkOrders.FindAsync(id); if (item is null) return null;
        if (item.Status == request.Status) return item;
        EnsureEditable(item);
        if (item.Kind == WorkKind.Receipt && request.Status != WorkStatus.Cancelled && !((item.Status == WorkStatus.Scheduled && request.Status == WorkStatus.QcPending) || (item.Status == WorkStatus.QcPending && request.Status == WorkStatus.ReadyToPutAway))) throw new InvalidOperationException("Phiếu nhập phải đi qua bước QC trước khi hoàn tất.");
        ValidateTransition(item, request); item.Status = request.Status; item.Disposition = request.Disposition ?? item.Disposition; if (request.Status == WorkStatus.Cancelled) { item.Note = $"Đã hủy: {request.Reason!.Trim()}"; if (item.ReplenishmentRequestId is Guid proposalId) { var proposal = await db.ReplenishmentRequests.FindAsync(proposalId); if (proposal is not null) proposal.Status = ReplenishmentStatus.Cancelled; } } item.UpdatedAt = DateTimeOffset.UtcNow;
        if (ShouldPost(item) && !item.StockPosted) await PostStockAsync(item);
        await AuditAsync("Status changed", $"{item.Code} → {item.Status}."); await db.SaveChangesAsync(); await transaction.CommitAsync(); return item;
    }
    public async Task AdjustAsync(AdjustmentRequest request) { var row = await BalanceAsync(request.Sku); if (string.IsNullOrWhiteSpace(request.Reason)) throw new InvalidOperationException("Lý do điều chỉnh là bắt buộc."); if (row.OnHand + request.Quantity < 0) throw new InvalidOperationException("Không thể điều chỉnh làm tồn kho âm."); row.OnHand += request.Quantity; await MoveAsync(row.Sku, row.Location, request.Quantity, StockMovementType.Adjustment, "ADJ", request.Reason); await db.SaveChangesAsync(); }
    public async Task CountAsync(CountRequest request) { var row = await BalanceAsync(request.Sku); if (request.Counted < 0 || string.IsNullOrWhiteSpace(request.Reason)) throw new InvalidOperationException("Kết quả kiểm kê hoặc lý do không hợp lệ."); var delta = request.Counted - row.OnHand; row.OnHand = request.Counted; await MoveAsync(row.Sku, row.Location, delta, StockMovementType.Count, "COUNT", request.Reason); await db.SaveChangesAsync(); }
    public async Task TransferAsync(TransferRequest request) { if (request.Quantity <= 0 || request.From == request.To) throw new InvalidOperationException("Điều chuyển không hợp lệ."); var source = await db.InventoryBalances.SingleOrDefaultAsync(x => x.Sku == request.Sku && x.Location == request.From) ?? throw new InvalidOperationException("Không tìm thấy tồn nguồn."); if (source.OnHand < request.Quantity) throw new InvalidOperationException("Tồn nguồn không đủ."); var target = await db.InventoryBalances.SingleOrDefaultAsync(x => x.Sku == request.Sku && x.Location == request.To); if (target is null) { target = new InventoryBalance { Sku = source.Sku, Product = source.Product, Location = request.To, OnHand = 0, ReorderLevel = source.ReorderLevel }; db.InventoryBalances.Add(target); } source.OnHand -= request.Quantity; target.OnHand += request.Quantity; await MoveAsync(source.Sku, $"{request.From} → {request.To}", request.Quantity, StockMovementType.Transfer, "TRF", null); await db.SaveChangesAsync(); }
    public async Task UpdatePolicyAsync(PolicyRequest request) { var policy = await db.WarehousePolicies.FindAsync(1) ?? new WarehousePolicy(); policy.SafetyBuffer = Math.Max(0, request.SafetyBuffer); if (db.Entry(policy).State == EntityState.Detached) db.WarehousePolicies.Add(policy); if (request.Sku is not null && request.ReorderLevel is not null) { var row = await BalanceAsync(request.Sku); row.ReorderLevel = Math.Max(0, request.ReorderLevel.Value); } await AuditAsync("Inventory policy updated", $"Safety buffer: {policy.SafetyBuffer}."); await db.SaveChangesAsync(); }
    public async Task<ReplenishmentRequest> CreateReplenishmentAsync(CreateReplenishmentRequest request) { if (request.Quantity <= 0) throw new InvalidOperationException("Số lượng đề xuất phải lớn hơn 0."); var row = await BalanceAsync(request.Sku); var item = new ReplenishmentRequest { Sku = row.Sku, Location = row.Location, Quantity = request.Quantity, RequestedBy = Actor }; db.ReplenishmentRequests.Add(item); await AuditAsync("Replenishment requested", $"{row.Sku}: đề xuất bổ sung {request.Quantity} đơn vị."); await db.SaveChangesAsync(); return item; }
    public async Task<ReplenishmentRequest?> SubmitReplenishmentAsync(Guid id)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var request = await db.ReplenishmentRequests.FindAsync(id);
        if (request is null) return null;
        if (request.Status is ReplenishmentStatus.Submitted or ReplenishmentStatus.Closed) return request;
        if (request.Status != ReplenishmentStatus.Draft) throw new InvalidOperationException("Đề xuất đã hủy không thể xác nhận.");
        var receipt = new WorkOrder { Code = await NextCodeAsync(WorkKind.Receipt), Kind = WorkKind.Receipt, Status = WorkStatus.Scheduled, Partner = "Procurement", Reference = $"RPL/{request.Id.ToString()[..8].ToUpperInvariant()}", Owner = Actor, Location = request.Location, Sku = request.Sku, Quantity = request.Quantity, Note = "Tạo từ đề xuất bổ sung", ReplenishmentRequestId = request.Id };
        db.WorkOrders.Add(receipt); request.Status = ReplenishmentStatus.Submitted; request.ReceiptWorkOrderId = receipt.Id;
        await AuditAsync("Replenishment submitted", $"{request.Sku}: tạo phiếu nhập {receipt.Code}.");
        await db.SaveChangesAsync(); await transaction.CommitAsync(); return request;
    }
    private static void EnsureEditable(WorkOrder item) { if (item.StockPosted || item.Status is WorkStatus.Cancelled or WorkStatus.Disposed) throw new InvalidOperationException("Chứng từ đã hoàn tất hoặc đã hủy, không thể thay đổi."); }
    public async Task<ReplenishmentRequest?> CancelReplenishmentAsync(Guid id) { var request = await db.ReplenishmentRequests.FindAsync(id); if (request is null) return null; if (request.Status != ReplenishmentStatus.Draft) throw new InvalidOperationException("Chỉ proposal Draft mới được hủy."); request.Status = ReplenishmentStatus.Cancelled; await AuditAsync("Replenishment cancelled", $"{request.Sku}: proposal {request.Id} đã hủy."); await db.SaveChangesAsync(); return request; }
    private void ValidateTransition(WorkOrder item, TransitionRequest request) { if (request.Status == WorkStatus.Cancelled) { if (string.IsNullOrWhiteSpace(request.Reason)) throw new InvalidOperationException("Lý do hủy là bắt buộc."); return; } if ((item.Kind is WorkKind.Receipt or WorkKind.Delivery) && request.Status is WorkStatus.ReadyToPutAway or WorkStatus.Packed && !item.ScanVerified) throw new InvalidOperationException("Phải quét mã trước khi hoàn tất chứng từ."); if (item.Kind == WorkKind.Rma && request.Status == WorkStatus.Restocked && (item.Status != WorkStatus.QcAccepted || request.Disposition != RmaDisposition.Restock)) throw new InvalidOperationException("RMA chỉ được restock sau khi nhận vật lý, QC đạt và chọn Restock."); if (item.Kind == WorkKind.Rma && request.Status == WorkStatus.Disposed && (item.Status is not (WorkStatus.QcAccepted or WorkStatus.QcHold) || request.Disposition is null or RmaDisposition.Restock)) throw new InvalidOperationException("Repair/RTV/Dispose chỉ thực hiện sau khi đã chốt QC."); }
    private bool ShouldPost(WorkOrder item) => item.Status is WorkStatus.ReadyToPutAway or WorkStatus.Packed or WorkStatus.Restocked;
    private async Task PostStockAsync(WorkOrder item) { var row = await BalanceAsync(item.Sku); var qty = item.Status == WorkStatus.Packed ? -item.Quantity : item.Quantity; if (qty < 0 && row.OnHand < item.Quantity) throw new InvalidOperationException("Không đủ tồn để bàn giao."); if (item.Status == WorkStatus.Restocked) row.Quarantine = Math.Max(0, row.Quarantine - item.Quantity); row.OnHand += qty; item.StockPosted = true; if (item.ReplenishmentRequestId is Guid requestId) { var request = await db.ReplenishmentRequests.FindAsync(requestId); if (request is not null) request.Status = ReplenishmentStatus.Closed; } await MoveAsync(item.Sku, item.Location, qty, item.Status == WorkStatus.ReadyToPutAway ? StockMovementType.Receipt : item.Status == WorkStatus.Packed ? StockMovementType.Delivery : StockMovementType.Rma, item.Code, null); }
    private async Task<InventoryBalance> BalanceAsync(string sku) => await db.InventoryBalances.FirstOrDefaultAsync(x => x.Sku == sku) ?? throw new InvalidOperationException("SKU không tồn tại.");
    private async Task<int> BufferAsync() => (await db.WarehousePolicies.FindAsync(1))?.SafetyBuffer ?? 2;
    private async Task<string> NextCodeAsync(WorkKind kind) { var prefix = kind switch { WorkKind.Receipt => "WH/IN", WorkKind.Delivery => "WH/OUT", _ => "RMA" }; var count = await db.WorkOrders.CountAsync(x => x.Kind == kind) + 1; return $"{prefix}/{count:00000}"; }
    private async Task MoveAsync(string sku, string location, int quantity, StockMovementType type, string reference, string? reason) { db.StockMovements.Add(new StockMovement { Sku = sku, Location = location, Quantity = quantity, Type = type, Reference = reference, Reason = reason }); await AuditAsync(type.ToString(), $"{sku}: {quantity:+#;-#;0} ({reference})"); }
    private Task AuditAsync(string action, string detail) { db.AuditEvents.Add(new AuditEvent { Action = action, Actor = Actor, Detail = detail }); return Task.CompletedTask; }
}
