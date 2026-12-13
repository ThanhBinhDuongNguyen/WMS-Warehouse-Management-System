using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Contracts;
using NexusOms.WmsRma.Api.Domain;

namespace NexusOms.WmsRma.Api.Services;

public partial class WmsService
{
    public async Task<Guid> ImportPurchaseOrderAsync(PurchaseOrderEnvelope envelope, string location, CancellationToken ct)
    {
        var order = envelope.Data;
        if (envelope.ContractId != "H01" || envelope.SchemaVersion != 2 || envelope.Kind != "COMMAND" ||
            envelope.Source != "PROC" || envelope.Target != "WMS" || envelope.LegalEntityId != order.LegalEntityId ||
            envelope.IdempotencyKey != $"{order.PoId}:{order.PoVersion}:{order.WarehouseId}" ||
            !IsUtc(envelope.OccurredAt) || !IsUtc(envelope.RecordedAt) || order.PoVersion < 1 ||
            !HasText(envelope.MessageId) || !HasText(envelope.CorrelationId) || !HasText(order.PoId) ||
            !HasText(order.VendorId) || order.Lines.Length is < 1 or > 250 ||
            order.Lines.Any(line => line is null || !Guid.TryParse(line.PoLineId, out _) || !HasText(line.SkuId)) ||
            order.Lines.Select(x => Guid.Parse(x.PoLineId)).Distinct().Count() != order.Lines.Length)
            throw new ArgumentException("Lệnh H01 không hợp lệ.");

        var lines = order.Lines.OrderBy(line => line.PoLineId, StringComparer.Ordinal)
            .Select(line => (line.PoLineId, line.SkuId, Quantity: OrderedQuantity(line), line.SerialRequired)).ToList();
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(order with
        {
            Lines = order.Lines.OrderBy(line => line.PoLineId, StringComparer.Ordinal).ToArray()
        })));
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var existing = await db.ProcurementReceiptPlans.SingleOrDefaultAsync(plan =>
            plan.LegalEntityId == order.LegalEntityId && plan.WarehouseId == order.WarehouseId &&
            plan.PurchaseOrderId == order.PoId, ct);
        if (existing is not null)
        {
            if (existing.PayloadHash != hash) throw new InvalidOperationException("PO đã có kế hoạch. Cần đối chiếu trước khi thay đổi.");
            return existing.Id;
        }
        var incomingKeys=lines.Select(x=>$"{order.PoId}:{order.PoVersion}:{x.PoLineId}").ToArray();
        var mappedWork=await db.SourceBindings.Where(x=>x.Dataset=="ReceiptPlans"&&x.Source=="Connected"&&incomingKeys.Contains(x.ExternalId)).Select(x=>x.WorkOrderId).ToListAsync(ct);
        if (await db.WorkOrders.AnyAsync(item => item.Kind == WorkKind.Receipt && item.Reference == order.PoId&&!mappedWork.Contains(item.Id), ct))
            throw new InvalidOperationException("PO đã có phiếu nhập thủ công. Cần đối chiếu trước khi kết nối.");

        var plan = new ProcurementReceiptPlan
        {
            LegalEntityId = order.LegalEntityId, WarehouseId = order.WarehouseId, PurchaseOrderId = order.PoId,
            PurchaseOrderVersion = order.PoVersion, PayloadHash = hash, CorrelationId = envelope.CorrelationId
        };
        db.ProcurementReceiptPlans.Add(plan);
        foreach (var line in lines)
        {
            var item = await ConnectedWorkAsync(new(WorkKind.Receipt, order.VendorId, order.PoId,
                "Procurement", location, line.SkuId, line.Quantity, null),$"{order.PoId}:{order.PoVersion}:{line.PoLineId}");
            item.ProcurementPlanId = plan.Id;
            item.ProcurementLineId = line.PoLineId;
            item.ProcurementExpectedQuantity = line.Quantity;
            item.ProcurementSerialRequired = line.SerialRequired;
            // The operator performs a blind count. Expected quantity remains on the server.
            if(item.Inspection is null)item.Quantity = 0;
            else if(item.Status is WorkStatus.ReadyToPutAway or WorkStatus.QcHold&&item.Inspection.RejectedQuantity is int rejected&&item.ProcurementQcDelivery is null)
                await RecordProcurementQcAsync(item,new(WorkStatus.ReadyToPutAway,CountedQuantity:item.Inspection.SecondCount??item.Inspection.FirstCount,RejectedQuantity:rejected,AcceptedSerials:SerialKeys(item.Serial)));
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return plan.Id;
    }

    private async Task RecordProcurementQcAsync(WorkOrder item, TransitionRequest request)
    {
        var expected = item.ProcurementExpectedQuantity!.Value;
        if (request.CountedQuantity is not int counted || request.RejectedQuantity is not int rejected ||
            counted <= 0 || rejected < 0 || rejected > counted || counted - rejected > expected)
            throw new InvalidOperationException("Cần số đếm và số loại hợp lệ. Số đạt không được vượt số đặt.");
        var accepted = counted - rejected;
        var serials = request.AcceptedSerials ?? [];
        if (serials.Any(value => !HasText(value) || value != value.Trim()) ||
            serials.Distinct(StringComparer.OrdinalIgnoreCase).Count() != serials.Length ||
            serials.Length != (item.ProcurementSerialRequired ? accepted : 0))
            throw new InvalidOperationException("Danh sách serial phải khớp số lượng đạt QC.");

        var plan = await db.ProcurementReceiptPlans.FindAsync(item.ProcurementPlanId) ??
            throw new InvalidOperationException("Không tìm thấy kế hoạch nhận hàng.");
        var id = Guid.NewGuid().ToString();
        var timestamp = DateTime.UtcNow.ToString("O");
        var grn = item.Code;
        var qc = $"QC/{item.Id:N}";
        var key = $"h02:{item.Id:N}";
        var payload = JsonSerializer.Serialize(new
        {
            messageId = id, contractId = "H02", schemaVersion = 2, kind = "EVENT", source = "WMS", target = "PROC",
            legalEntityId = plan.LegalEntityId, correlationId = plan.CorrelationId, occurredAt = timestamp,
            recordedAt = timestamp, idempotencyKey = key,
            data = new
            {
                grnId = grn, qcId = qc, poId = plan.PurchaseOrderId, poVersion = plan.PurchaseOrderVersion, warehouseId = plan.WarehouseId,
                lines = new[] { new { grnLineId = item.Id.ToString(), poLineId = item.ProcurementLineId, skuId = item.Sku, uom = "EA",
                    countedQty = Number(counted), acceptedQty = Number(accepted), rejectedQty = Number(rejected),
                    serials, evidenceRef = item.Code } }
            }
        });
        db.ProcurementQcOutbox.Add(new ProcurementQcOutbox
        {
            WorkOrderId = item.Id, MessageId = id, CorrelationId = plan.CorrelationId, IdempotencyKey = key, PayloadJson = payload
        });
        item.Quantity = accepted;
        item.ProcurementQcDelivery = "Pending";
        if (accepted < expected)
        {
            var openQuantity = expected - accepted;
            var followUp = await AddWorkOrderAsync(new(WorkKind.Receipt, item.Partner, item.Reference, item.Owner,
                item.Location, item.Sku, openQuantity, $"Nhận phần còn mở sau {item.Code}"));
            followUp.ProcurementPlanId = plan.Id;
            followUp.ProcurementParentWorkOrderId = item.Id;
            followUp.ProcurementLineId = item.ProcurementLineId;
            followUp.ProcurementExpectedQuantity = openQuantity;
            followUp.ProcurementSerialRequired = item.ProcurementSerialRequired;
            followUp.Quantity = 0;
        }
    }

    private async Task EnsureSameProcurementQcAsync(WorkOrder item, TransitionRequest request)
    {
        var recorded = await db.ProcurementQcOutbox.FindAsync(item.Id);
        if (recorded is null) throw new InvalidOperationException("Không tìm thấy kết quả QC đã ghi.");
        using var payload = JsonDocument.Parse(recorded.PayloadJson);
        var line = payload.RootElement.GetProperty("data").GetProperty("lines")[0];
        if (request.CountedQuantity is not int counted || request.RejectedQuantity is not int rejected ||
            line.GetProperty("countedQty").GetString() != Number(counted) || line.GetProperty("rejectedQty").GetString() != Number(rejected) ||
            !line.GetProperty("serials").EnumerateArray().Select(x => x.GetString()).SequenceEqual(request.AcceptedSerials ?? []))
            throw new InvalidOperationException("Kết quả QC đã ghi có nội dung khác.");
    }

    private static int OrderedQuantity(PurchaseOrderItem line)
    {
        if (line.Uom != "EA" || !int.TryParse(line.Qty, NumberStyles.None, CultureInfo.InvariantCulture, out var quantity) || quantity <= 0)
            throw new ArgumentException("WMS nhận số lượng nguyên dương theo đơn vị EA.");
        return quantity;
    }

    private static bool HasText(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 256;
    private static bool IsUtc(string value) => value.EndsWith('Z') && DateTimeOffset.TryParse(value, out _);
    private static string Number(int quantity) => quantity.ToString(CultureInfo.InvariantCulture);
}
