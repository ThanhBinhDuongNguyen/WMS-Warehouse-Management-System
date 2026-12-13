using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Contracts;
using NexusOms.WmsRma.Api.Domain;

namespace NexusOms.WmsRma.Api.Services;

public partial class WmsService
{
    public async Task<string?> ChangePurchaseOrderAsync(PurchaseOrderChangeRequest request, string location, CancellationToken ct)
    {
        var change = request.Change;
        if (request.Phase is not ("prepare" or "commit" or "abort") || change.Kind is not ("amend" or "cancel") ||
            change.Id == Guid.Empty || !HasText(change.PoId) || change.ExpectedVersion < 1 ||
            change.Lines.Length is < 1 or > 250 || change.Lines.Any(x => x is null || x.LineId == Guid.Empty) ||
            change.Lines.Select(x => x.LineId).Distinct().Count() != change.Lines.Length ||
            (change.Kind == "amend"
                ? change.NewVersion <= change.ExpectedVersion || !HasText(change.VendorId) ||
                    change.Lines.Any(x => x.Quantity <= 0 || x.ExpectedOpen is not null || !HasText(x.Sku))
                : change.NewVersion != change.ExpectedVersion || change.Lines.Any(x => x.Quantity < 0 ||
                    x.ExpectedOpen is not int expected || x.Quantity >= expected)))
            throw new ArgumentException("Lệnh thay đổi PO không hợp lệ.");

        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(change with
        {
            Lines = change.Lines.OrderBy(x => x.LineId).ToArray()
        })));
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var plan = await db.ProcurementReceiptPlans.SingleOrDefaultAsync(x => x.PurchaseOrderId == change.PoId &&
            x.LegalEntityId == change.LegalEntityId && x.WarehouseId == change.WarehouseId, ct);
        if (plan is null) return request.Phase == "prepare" ? "PLAN_NOT_FOUND" : throw new InvalidOperationException("Không tìm thấy kế hoạch PO.");
        var recorded = await db.ProcurementPlanChanges.FindAsync([change.Id], ct);
        if (recorded is not null && (recorded.PlanId != plan.Id || recorded.PayloadHash != hash))
            throw new InvalidOperationException("ID thay đổi PO đã được dùng với nội dung khác.");

        if (request.Phase == "prepare")
        {
            if (recorded is not null)
                return recorded.Status is "Prepared" or "Committed" ? null : recorded.Reason ?? "CHANGE_ABORTED";
            await RequirePlanWriterAsync(WorkKind.Receipt,"Connected");
            var rejection = await CheckPurchaseOrderChangeAsync(plan, change, ct);
            db.ProcurementPlanChanges.Add(new ProcurementPlanChange
            {
                Id = change.Id, PlanId = plan.Id, PayloadHash = hash,
                Status = rejection is null ? "Prepared" : "Rejected", Reason = rejection
            });
            if (rejection is null) Audit("Purchase order change prepared", change.PoId);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return rejection;
        }

        var terminal = request.Phase == "commit" ? "Committed" : "Aborted";
        if (recorded?.Status == terminal) return null;
        if (recorded?.Status != "Prepared") throw new InvalidOperationException("Thay đổi PO chưa được WMS giữ.");
        if (request.Phase == "commit")
        {
            await RequirePlanWriterAsync(WorkKind.Receipt,"Connected");
            var open = await db.WorkOrders.Where(x => x.ProcurementPlanId == plan.Id &&
                x.Status == WorkStatus.Scheduled).ToListAsync(ct);
            if (change.Kind == "amend")
            {
                foreach (var item in open) ResizeOpenReceipt(item, 0);
                foreach (var line in change.Lines)
                {
                    var item = await ConnectedWorkAsync(new(WorkKind.Receipt, change.VendorId!, change.PoId,
                        "Procurement", location, line.Sku!, line.Quantity, null),$"{change.PoId}:{change.NewVersion}:{line.LineId}");
                    item.ProcurementPlanId = plan.Id;
                    item.ProcurementLineId = line.LineId.ToString();
                    item.ProcurementSerialRequired = line.SerialRequired;
                    item.ProcurementExpectedQuantity = line.Quantity;
                    item.Quantity = 0;
                }
                plan.PurchaseOrderVersion = change.NewVersion;
            }
            else
            {
                foreach (var line in change.Lines)
                    ResizeOpenReceipt(open.Single(x => x.ProcurementLineId == line.LineId.ToString()), line.Quantity);
            }
        }
        recorded.Status = terminal;
        Audit("Purchase order change " + terminal, change.PoId);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return null;
    }

    private async Task<string?> CheckPurchaseOrderChangeAsync(ProcurementReceiptPlan plan, PurchaseOrderChange change, CancellationToken ct)
    {
        if (plan.PurchaseOrderVersion != change.ExpectedVersion) return "ISSUE_VERSION_CHANGED";
        if (await db.ProcurementPlanChanges.AnyAsync(x => x.PlanId == plan.Id && x.Status == "Prepared", ct))
            return "PLAN_CHANGE_IN_PROGRESS";
        var items = await db.WorkOrders.Include(x=>x.Inspection).Where(x => x.ProcurementPlanId == plan.Id).ToListAsync(ct);
        if(items.Any(x=>x.Inspection is not null))return "COUNT_ALREADY_LOCKED";
        if (items.Any(x => x.Status == WorkStatus.QcPending || x.Status == WorkStatus.Scheduled && x.ScanVerified ||
            x.ProcurementQcDelivery is not (null or "Acknowledged"))) return "QC_IN_PROGRESS";
        if (change.Kind == "amend")
        {
            if (items.Any(x => x.ProcurementQcDelivery != null)) return "RECEIPT_ALREADY_RECORDED";
            var skus = change.Lines.Select(x => x.Sku!).Distinct().ToArray();
            return await db.InventoryBalances.Where(x => skus.Contains(x.Sku)).Select(x => x.Sku).Distinct().CountAsync(ct) == skus.Length
                ? null : "SKU_NOT_IN_WMS";
        }
        foreach (var line in change.Lines)
        {
            var open = items.Where(x => x.Status == WorkStatus.Scheduled && x.ProcurementLineId == line.LineId.ToString()).ToList();
            if (open.Count != 1 || open[0].ProcurementExpectedQuantity != line.ExpectedOpen) return "OPEN_QUANTITY_CHANGED";
        }
        return null;
    }

    private async Task EnsureReceiptPlanNotHeldAsync(WorkOrder item)
    {
        if (item.ProcurementPlanId is Guid id && item.ProcurementQcDelivery is null &&
            await db.ProcurementPlanChanges.AnyAsync(x => x.PlanId == id && x.Status == "Prepared"))
            throw new InvalidOperationException("PO đang chờ Procurement hoàn tất thay đổi.");
    }

    private static void ResizeOpenReceipt(WorkOrder item, int quantity)
    {
        item.ProcurementExpectedQuantity = quantity;
        if (quantity == 0)
        {
            item.Status = WorkStatus.Cancelled;
            item.Note = "Phần chưa nhận đã được hủy theo thay đổi PO.";
        }
        item.UpdatedAt = DateTimeOffset.UtcNow;
    }
}
