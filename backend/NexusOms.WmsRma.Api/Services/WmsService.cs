using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Contracts;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Domain;

namespace NexusOms.WmsRma.Api.Services;

public partial class WmsService(WmsDbContext db, IHttpContextAccessor? context = null)
{
    private string Actor => context?.HttpContext?.User.Identity?.Name ?? "local-operator";

    public static int Atp(InventoryBalance row, int safetyBuffer) =>
        Math.Max(0, row.OnHand - row.Quarantine - row.Reserved - safetyBuffer);

    public async Task<List<InventoryResponse>> InventoryAsync()
    {
        var buffer = await BufferAsync();
        return await db.InventoryBalances.OrderBy(x => x.Sku).ThenBy(x => x.Location)
            .Select(x => new InventoryResponse(x.Sku, x.Product, x.Location, x.OnHand, x.Reserved,
                x.Quarantine, Math.Max(0, x.OnHand - x.Quarantine - x.Reserved - buffer), x.ReorderLevel))
            .ToListAsync();
    }

    public async Task<WorkOrder> CreateAsync(CreateWorkOrderRequest request)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (request.Kind == WorkKind.Receipt && await db.ProcurementReceiptPlans.AnyAsync(plan => plan.PurchaseOrderId == request.Reference.Trim()))
            throw new InvalidOperationException("PO đã có kế hoạch nhận từ Procurement.");
        var item = await AddWorkOrderAsync(request);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return item;
    }

    private async Task<WorkOrder> AddWorkOrderAsync(CreateWorkOrderRequest request)
    {
        if (request.Quantity <= 0 || string.IsNullOrWhiteSpace(request.Sku) || string.IsNullOrWhiteSpace(request.Location))
            throw new InvalidOperationException("Cần SKU, vị trí và số lượng lớn hơn 0.");
        var status = request.Kind switch
        {
            WorkKind.Receipt => WorkStatus.Scheduled,
            WorkKind.Delivery => WorkStatus.Reserved,
            WorkKind.Rma => WorkStatus.AwaitingReceipt,
            _ => throw new InvalidOperationException("Loại chứng từ không hợp lệ.")
        };
        var item = new WorkOrder
        {
            Code = await NextCodeAsync(request.Kind), Kind = request.Kind, Status = status,
            Partner = request.Partner, Reference = request.Reference, Owner = request.Owner,
            Location = request.Location.Trim(), Sku = request.Sku.Trim(), Quantity = request.Quantity, Note = request.Note
        };
        if (item.Kind == WorkKind.Delivery) await ReserveAsync(item);
        else await BalanceAsync(item.Sku, item.Location, allowNewLocation: true);
        db.WorkOrders.Add(item);
        Audit("Created", $"{item.Code} được tạo.");
        return item;
    }

    public async Task<WorkOrder?> UpdateAsync(Guid id, UpdateWorkOrderRequest request)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var item = await db.WorkOrders.FindAsync(id);
        if (item is null) return null;
        if (item.ProcurementPlanId is not null) throw new InvalidOperationException("Thông tin PO được quản lý tại Procurement.");
        EnsureEditable(item);
        if (request.Quantity <= 0 || string.IsNullOrWhiteSpace(request.Sku) || string.IsNullOrWhiteSpace(request.Location))
            throw new InvalidOperationException("Cần SKU, vị trí và số lượng lớn hơn 0.");
        var stockFieldsChanged = request.Sku.Trim() != item.Sku || request.Quantity != item.Quantity || request.Location.Trim() != item.Location;
        if (stockFieldsChanged && (item.ReplenishmentRequestId is not null || item.StockHold != WorkStockHold.None ||
            item.Status is not (WorkStatus.Scheduled or WorkStatus.AwaitingReceipt or WorkStatus.Reserved)))
            throw new InvalidOperationException("Không thể đổi SKU, vị trí hoặc số lượng khi đã giữ tồn hoặc bắt đầu xử lý.");
        if (stockFieldsChanged) await BalanceAsync(request.Sku.Trim(), request.Location.Trim(), allowNewLocation: item.Kind != WorkKind.Delivery);
        if (stockFieldsChanged || request.Serial != item.Serial) item.ScanVerified = false;
        item.Partner = request.Partner;
        item.Reference = request.Reference;
        item.Owner = request.Owner;
        item.Location = request.Location.Trim();
        item.Sku = request.Sku.Trim();
        item.Quantity = request.Quantity;
        item.Note = request.Note;
        item.Serial = request.Serial;
        item.ReturnReason = request.ReturnReason;
        item.UpdatedAt = DateTimeOffset.UtcNow;
        Audit("Updated", $"{item.Code} được cập nhật.");
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return item;
    }

    public async Task<WorkOrder?> VerifyScanAsync(Guid id, string code)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var item = await db.WorkOrders.FindAsync(id);
        if (item is null) return null;
        EnsureEditable(item);
        await EnsureReceiptPlanNotHeldAsync(item);
        var expected = string.IsNullOrWhiteSpace(item.Serial) ? item.Sku : item.Serial;
        if (string.IsNullOrWhiteSpace(code) || !string.Equals(code.Trim(), expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Mã quét không khớp SKU hoặc serial đã khai báo.");
        if (item.ScanVerified) return item;
        item.ScanVerified = true;
        item.UpdatedAt = DateTimeOffset.UtcNow;
        Audit("Barcode verified", item.Code);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return item;
    }

    public async Task<WorkOrder?> TransitionAsync(Guid id, TransitionRequest request)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var item = await db.WorkOrders.FindAsync(id);
        if (item is null) return null;
        if (item.ProcurementPlanId is not null)
        {
            if (request.Status == WorkStatus.Cancelled) throw new InvalidOperationException("PO đã liên kết cần đối chiếu tại Procurement trước khi hủy.");
            if (request.Status == WorkStatus.ReadyToPutAway && item.ProcurementQcDelivery is not null)
            {
                await EnsureSameProcurementQcAsync(item, request);
                return item;
            }
            if (request.Status == WorkStatus.PutAway && item.ProcurementQcDelivery != "Acknowledged")
                throw new InvalidOperationException("Chờ Procurement xác nhận kết quả QC.");
        }
        if (item.Status == request.Status) return item;
        EnsureEditable(item);
        await EnsureReceiptPlanNotHeldAsync(item);
        ValidateTransition(item, request);
        if (request.Status == WorkStatus.ReadyToPutAway && item.ProcurementPlanId is not null)
        {
            await RecordProcurementQcAsync(item, request);
            if (item.Quantity == 0) request = request with { Status = WorkStatus.QcHold };
        }

        if (item.Kind == WorkKind.Delivery && item.StockHold == WorkStockHold.None &&
            request.Status is WorkStatus.Picking or WorkStatus.Packed or WorkStatus.HandedOver)
            await ReserveAsync(item);
        if (item.Kind == WorkKind.Rma && request.Status == WorkStatus.PhysicallyReceived)
            await ReceiveReturnAsync(item);
        if (request.Status is WorkStatus.PutAway or WorkStatus.HandedOver or WorkStatus.Restocked or WorkStatus.Disposed)
            await PostStockAsync(item, request.Status);
        if (request.Status == WorkStatus.Cancelled)
        {
            if (item.StockHold == WorkStockHold.Reserved)
            {
                var row = await BalanceAsync(item.Sku, item.Location);
                row.Reserved -= item.Quantity;
                item.StockHold = WorkStockHold.None;
            }
            item.Note = $"Đã hủy: {request.Reason!.Trim()}";
        }
        if (item.ReplenishmentRequestId is Guid proposalId &&
            request.Status is WorkStatus.Cancelled or WorkStatus.PutAway)
        {
            var proposal = await db.ReplenishmentRequests.FindAsync(proposalId);
            if (proposal is not null)
                proposal.Status = request.Status == WorkStatus.PutAway ? ReplenishmentStatus.Closed : ReplenishmentStatus.Cancelled;
        }

        item.Status = request.Status;
        item.Disposition = request.Disposition ?? item.Disposition;
        item.UpdatedAt = DateTimeOffset.UtcNow;
        Audit("Status changed", $"{item.Code} → {item.Status}.");
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return item;
    }

    private static void ValidateTransition(WorkOrder item, TransitionRequest request)
    {
        if (request.Status == WorkStatus.Cancelled)
        {
            if (string.IsNullOrWhiteSpace(request.Reason))
                throw new InvalidOperationException("Lý do hủy là bắt buộc.");
            if (item.Kind == WorkKind.Rma && item.Status != WorkStatus.AwaitingReceipt)
                throw new InvalidOperationException("Hàng hoàn đã nhận phải được chốt QC và xử lý.");
            return;
        }
        var valid = (item.Kind, item.Status, request.Status) switch
        {
            (WorkKind.Receipt, WorkStatus.Scheduled, WorkStatus.QcPending) => true,
            (WorkKind.Receipt, WorkStatus.QcPending, WorkStatus.ReadyToPutAway) => item.ScanVerified,
            (WorkKind.Receipt, WorkStatus.ReadyToPutAway, WorkStatus.PutAway) => item.ScanVerified,
            (WorkKind.Delivery, WorkStatus.Reserved, WorkStatus.Picking) => true,
            (WorkKind.Delivery, WorkStatus.Picking, WorkStatus.Packed) => item.ScanVerified,
            (WorkKind.Delivery, WorkStatus.Packed, WorkStatus.HandedOver) => item.ScanVerified,
            (WorkKind.Rma, WorkStatus.AwaitingReceipt, WorkStatus.PhysicallyReceived) => true,
            (WorkKind.Rma, WorkStatus.PhysicallyReceived, WorkStatus.QcAccepted or WorkStatus.QcHold) => true,
            (WorkKind.Rma, WorkStatus.QcAccepted, WorkStatus.Restocked) => request.Disposition == RmaDisposition.Restock,
            (WorkKind.Rma, WorkStatus.QcAccepted or WorkStatus.QcHold, WorkStatus.Disposed) =>
                request.Disposition is RmaDisposition.Repair or RmaDisposition.Rtv or RmaDisposition.Dispose,
            _ => false
        };
        if (!valid) throw new InvalidOperationException("Bước tiếp theo, mã quét hoặc quyết định QC không hợp lệ.");
    }

    private async Task ReserveAsync(WorkOrder item)
    {
        var row = await BalanceAsync(item.Sku, item.Location);
        if (Atp(row, await BufferAsync()) < item.Quantity)
            throw new InvalidOperationException($"Tồn khả dụng không đủ cho {item.Sku} tại {item.Location}.");
        row.Reserved += item.Quantity;
        item.StockHold = WorkStockHold.Reserved;
        Audit("Reserved", $"{item.Code}: {item.Sku} tại {item.Location}, {item.Quantity}.");
    }

    private async Task ReceiveReturnAsync(WorkOrder item)
    {
        var row = await BalanceAsync(item.Sku, item.Location, allowNewLocation: true);
        row.OnHand = checked(row.OnHand + item.Quantity);
        row.Quarantine = checked(row.Quarantine + item.Quantity);
        item.StockHold = WorkStockHold.Quarantined;
        Move(row, item.Quantity, StockMovementType.Rma, item.Code, "Nhận hàng vào cách ly");
    }

    private async Task PostStockAsync(WorkOrder item, WorkStatus status)
    {
        var row = await BalanceAsync(item.Sku, item.Location, allowNewLocation: status is WorkStatus.PutAway or WorkStatus.Restocked);
        if (status == WorkStatus.PutAway)
        {
            row.OnHand = checked(row.OnHand + item.Quantity);
            Move(row, item.Quantity, StockMovementType.Receipt, item.Code, "Xác nhận cất hàng");
        }
        else if (status == WorkStatus.HandedOver)
        {
            if (row.Reserved < item.Quantity || row.OnHand - row.Quarantine < item.Quantity)
                throw new InvalidOperationException("Tồn giữ hoặc tồn vật lý không đủ để bàn giao.");
            row.Reserved -= item.Quantity;
            row.OnHand -= item.Quantity;
            Move(row, -item.Quantity, StockMovementType.Delivery, item.Code, "Bàn giao");
        }
        else if (item.StockHold == WorkStockHold.Quarantined)
        {
            if (row.Quarantine < item.Quantity)
                throw new InvalidOperationException("Không đủ tồn cách ly cho chứng từ hoàn này.");
            row.Quarantine -= item.Quantity;
            var delta = status == WorkStatus.Restocked ? 0 : -item.Quantity;
            row.OnHand += delta;
            Move(row, delta, StockMovementType.Rma, item.Code, status == WorkStatus.Restocked ? "Nhập lại sau QC" : "Xuất khỏi cách ly");
        }
        else if (status == WorkStatus.Restocked)
        {
            // Returns in progress before the migration did not book physical stock at receipt.
            row.OnHand = checked(row.OnHand + item.Quantity);
            Move(row, item.Quantity, StockMovementType.Rma, item.Code, "Nhập lại hàng hoàn từ phiên bản cũ");
        }
        item.StockHold = WorkStockHold.None;
        item.StockPosted = true;
    }

    public async Task AdjustAsync(AdjustmentRequest request)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var row = await BalanceAsync(request.Sku, request.Location);
        if (string.IsNullOrWhiteSpace(request.Reason)) throw new InvalidOperationException("Lý do điều chỉnh là bắt buộc.");
        SetPhysicalStock(row, (long)row.OnHand + request.Quantity);
        Move(row, request.Quantity, StockMovementType.Adjustment, "ADJ", request.Reason);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task CountAsync(CountRequest request)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var row = await BalanceAsync(request.Sku, request.Location);
        if (string.IsNullOrWhiteSpace(request.Reason)) throw new InvalidOperationException("Lý do kiểm kê là bắt buộc.");
        var delta = request.Counted - (long)row.OnHand;
        SetPhysicalStock(row, request.Counted);
        Move(row, checked((int)delta), StockMovementType.Count, "COUNT", request.Reason);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task TransferAsync(TransferRequest request)
    {
        if (request.Quantity <= 0 || string.IsNullOrWhiteSpace(request.From) || string.IsNullOrWhiteSpace(request.To) ||
            request.From.Trim() == request.To.Trim())
            throw new InvalidOperationException("Điều chuyển không hợp lệ.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var source = await BalanceAsync(request.Sku, request.From);
        SetPhysicalStock(source, (long)source.OnHand - request.Quantity);
        var target = await BalanceAsync(request.Sku, request.To, allowNewLocation: true);
        target.OnHand = checked(target.OnHand + request.Quantity);
        var reference = $"TRF-{Guid.NewGuid():N}";
        Move(source, -request.Quantity, StockMovementType.Transfer, reference, $"Điều chuyển đến {target.Location}");
        Move(target, request.Quantity, StockMovementType.Transfer, reference, $"Nhận điều chuyển từ {source.Location}");
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private static void SetPhysicalStock(InventoryBalance row, long value)
    {
        if (value < (long)row.Reserved + row.Quarantine || value > int.MaxValue)
            throw new InvalidOperationException("Tồn vật lý phải đủ cho tồn giữ và tồn cách ly.");
        row.OnHand = (int)value;
    }

    public async Task UpdatePolicyAsync(PolicyRequest request)
    {
        if (request.SafetyBuffer < 0 || request.ReorderLevel is < 0)
            throw new InvalidOperationException("Safety buffer và reorder level không được âm.");
        if ((request.Sku is null) != (request.ReorderLevel is null) ||
            request.Sku is not null && string.IsNullOrWhiteSpace(request.Location))
            throw new InvalidOperationException("Cấu hình reorder cần có đủ SKU, vị trí và reorder level.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var policy = await db.WarehousePolicies.FindAsync(1) ?? new WarehousePolicy();
        policy.SafetyBuffer = request.SafetyBuffer;
        if (db.Entry(policy).State == EntityState.Detached) db.WarehousePolicies.Add(policy);
        if (request.Sku is not null && request.ReorderLevel is int level)
        {
            var location = request.Location!.Trim();
            var row = await db.InventoryBalances.SingleOrDefaultAsync(x => x.Sku == request.Sku.Trim() && x.Location == location);
            if (row is null) throw new InvalidOperationException("Không tìm thấy SKU tại vị trí để cập nhật reorder level.");
            row.ReorderLevel = level;
        }
        Audit("Inventory policy updated", $"Safety buffer: {policy.SafetyBuffer}.");
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task<int> SafetyBufferAsync() =>
        await db.WarehousePolicies.AsNoTracking().Where(x => x.Id == 1).Select(x => (int?)x.SafetyBuffer).SingleOrDefaultAsync() ?? 2;

    public async Task<ReplenishmentPlan> PlanReplenishmentAsync(ReplenishmentPlanRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Sku) || string.IsNullOrWhiteSpace(request.Location) ||
            request.AverageDailyDemand is null or < 0 or > 100_000 ||
            request.LeadDays is < 1 or > 365 || request.CoverageDays is < 0 or > 365 ||
            request.SafetyStock is < 0 or > 1_000_000 || request.ConfirmedIncoming is < 0 or > 1_000_000 ||
            request.MinimumOrder is < 0 or > 1_000_000 || request.PackSize is < 1 or > 1_000_000)
            throw new InvalidOperationException("Kiểm tra SKU, vị trí, nhu cầu, thời gian chờ và quy cách đặt hàng.");
        var row = await BalanceAsync(request.Sku.Trim(), request.Location);
        var demand = request.AverageDailyDemand.Value;
        var leadDemand = (int)decimal.Ceiling(demand * request.LeadDays);
        var reorderPoint = leadDemand + request.SafetyStock;
        var target = (int)decimal.Ceiling(demand * (request.LeadDays + request.CoverageDays)) + request.SafetyStock;
        var position = (long)row.OnHand - row.Reserved - row.Quarantine + request.ConfirmedIncoming;
        var gap = target - position;
        var units = position <= reorderPoint && gap > 0
            ? (long)decimal.Ceiling((decimal)Math.Max(gap, request.MinimumOrder) / request.PackSize) * request.PackSize
            : 0;
        if (position is < int.MinValue or > int.MaxValue || units > int.MaxValue)
            throw new InvalidOperationException("Số lượng vượt giới hạn hỗ trợ.");
        return new(row.OnHand, row.Reserved, row.Quarantine, leadDemand, request.ConfirmedIncoming,
            (int)position, reorderPoint, target, (int)units);
    }

    public async Task<ReplenishmentRequest> CreateReplenishmentAsync(CreateReplenishmentRequest request)
    {
        if (request.Quantity <= 0) throw new InvalidOperationException("Số lượng đề xuất phải lớn hơn 0.");
        var row = await BalanceAsync(request.Sku, request.Location);
        var item = new ReplenishmentRequest { Sku = row.Sku, Location = row.Location, Quantity = request.Quantity, RequestedBy = Actor };
        db.ReplenishmentRequests.Add(item);
        Audit("Replenishment requested", $"{row.Sku}: đề xuất bổ sung {request.Quantity} đơn vị.");
        await db.SaveChangesAsync();
        return item;
    }

    public async Task<ReplenishmentRequest?> SubmitReplenishmentAsync(Guid id)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var request = await db.ReplenishmentRequests.FindAsync(id);
        if (request is null) return null;
        if (request.Status is ReplenishmentStatus.Submitted or ReplenishmentStatus.Closed) return request;
        if (request.Status != ReplenishmentStatus.Draft) throw new InvalidOperationException("Đề xuất đã hủy không thể xác nhận.");
        var receipt = await AddWorkOrderAsync(new(WorkKind.Receipt, "Procurement", $"RPL/{request.Id.ToString()[..8].ToUpperInvariant()}",
            Actor, request.Location, request.Sku, request.Quantity, "Tạo từ đề xuất bổ sung cục bộ"));
        receipt.ReplenishmentRequestId = request.Id;
        request.Status = ReplenishmentStatus.Submitted;
        request.ReceiptWorkOrderId = receipt.Id;
        Audit("Replenishment submitted", $"{request.Sku}: tạo phiếu nhập {receipt.Code}.");
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return request;
    }

    public async Task<ReplenishmentRequest?> CancelReplenishmentAsync(Guid id)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var request = await db.ReplenishmentRequests.FindAsync(id);
        if (request is null) return null;
        if (request.Status != ReplenishmentStatus.Draft) throw new InvalidOperationException("Chỉ proposal Draft mới được hủy.");
        request.Status = ReplenishmentStatus.Cancelled;
        Audit("Replenishment cancelled", request.Id.ToString());
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return request;
    }

    public async Task<OmsReleaseResult> ImportOmsReleaseAsync(OmsReleaseCommand command)
    {
        if (!Guid.TryParse(command.ReleaseId, out var releaseId) || command.ReleaseVersion < 1 ||
            string.IsNullOrWhiteSpace(command.DemandId) || command.Lines is not { Length: > 0 and <= 100 } ||
            command.Lines.Any(x => x is null || string.IsNullOrWhiteSpace(x.DemandLineId)) ||
            command.Lines.Select(x => x.DemandLineId).Distinct(StringComparer.Ordinal).Count() != command.Lines.Length)
            throw new ArgumentException("Lệnh xuất thiếu định danh hoặc có dòng trùng.");
        var id = releaseId.ToString("N");
        var lines = command.Lines.OrderBy(line => line.DemandLineId, StringComparer.Ordinal).ToArray();
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(command with { ReleaseId = id, Lines = lines })));
        await using var transaction = await db.Database.BeginTransactionAsync();
        var existing = await FindReleaseAsync(id);
        if (existing is not null)
        {
            if (existing.PayloadHash != hash) throw new InvalidOperationException("Mã phát hành đã được dùng với nội dung khác.");
            return ToReleaseResult(existing);
        }
        var release = new OmsRelease { Id = id, PayloadHash = hash };
        foreach (var line in lines)
        {
            var workOrder = await AddWorkOrderAsync(new(WorkKind.Delivery, "OMS", command.DemandId,
                "OMS", line.Location, line.SkuId, line.Qty, $"OMS release {id} / {line.DemandLineId}"));
            release.Lines.Add(new OmsReleaseLine { ReleaseId = id, DemandLineId = line.DemandLineId, WorkOrder = workOrder });
        }
        db.OmsReleases.Add(release);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return ToReleaseResult(release);
    }

    public async Task<OmsReleaseResult?> GetOmsReleaseAsync(Guid id) =>
        await FindReleaseAsync(id.ToString("N")) is { } release ? ToReleaseResult(release) : null;

    private Task<OmsRelease?> FindReleaseAsync(string id) =>
        db.OmsReleases.Include(x => x.Lines).ThenInclude(x => x.WorkOrder).SingleOrDefaultAsync(x => x.Id == id);

    private static OmsReleaseResult ToReleaseResult(OmsRelease release) =>
        new(release.Id, release.Lines.OrderBy(x => x.DemandLineId, StringComparer.Ordinal)
            .Select(x => new OmsReleaseLineResult(x.DemandLineId, x.WorkOrder.Id, x.WorkOrder.Code, x.WorkOrder.Status)).ToArray());

    private static void EnsureEditable(WorkOrder item)
    {
        if (item.StockPosted || item.Status == WorkStatus.Cancelled)
            throw new InvalidOperationException("Chứng từ đã hoàn tất hoặc đã hủy.");
    }

    private async Task<InventoryBalance> BalanceAsync(string sku, string? location, bool allowNewLocation = false)
    {
        if (!string.IsNullOrWhiteSpace(location))
        {
            var normalizedLocation = location.Trim();
            var exact = db.InventoryBalances.Local.FirstOrDefault(x => x.Sku == sku && x.Location == normalizedLocation)
                ?? await db.InventoryBalances.SingleOrDefaultAsync(x => x.Sku == sku && x.Location == normalizedLocation);
            if (exact is not null) return exact;
            if (!allowNewLocation) throw new InvalidOperationException("Không tìm thấy SKU tại vị trí yêu cầu.");
            var existing = await db.InventoryBalances.AsNoTracking().FirstOrDefaultAsync(x => x.Sku == sku)
                ?? throw new InvalidOperationException("SKU chưa được khai báo.");
            var created = new InventoryBalance { Sku = sku, Location = normalizedLocation, Product = existing.Product, ReorderLevel = existing.ReorderLevel };
            db.InventoryBalances.Add(created);
            return created;
        }
        var rows = await db.InventoryBalances.Where(x => x.Sku == sku).Take(2).ToListAsync();
        return rows.Count switch
        {
            1 => rows[0],
            0 => throw new InvalidOperationException("SKU không tồn tại."),
            _ => throw new InvalidOperationException("SKU có nhiều vị trí. Hãy chọn một vị trí cụ thể.")
        };
    }

    private async Task<int> BufferAsync() => (await db.WarehousePolicies.FindAsync(1))?.SafetyBuffer ?? 2;

    private async Task<string> NextCodeAsync(WorkKind kind)
    {
        var prefix = kind switch { WorkKind.Receipt => "WH/IN", WorkKind.Delivery => "WH/OUT", _ => "RMA" };
        var pending = db.ChangeTracker.Entries<WorkOrder>().Count(x => x.State == EntityState.Added && x.Entity.Kind == kind);
        var number = await db.WorkOrders.CountAsync(x => x.Kind == kind) + pending + 1;
        return $"{prefix}/{number:00000}";
    }

    private void Move(InventoryBalance row, int quantity, StockMovementType type, string reference, string reason)
    {
        db.StockMovements.Add(new StockMovement { Sku = row.Sku, Location = row.Location, Quantity = quantity,
            Type = type, Reference = reference, Reason = reason });
        Audit(type.ToString(), $"{row.Sku} tại {row.Location}: {quantity:+#;-#;0} ({reference})");
    }

    private void Audit(string action, string detail) =>
        db.AuditEvents.Add(new AuditEvent { Action = action, Actor = Actor, Detail = detail });
}
