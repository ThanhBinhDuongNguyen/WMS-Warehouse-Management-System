using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Domain;

namespace NexusOms.WmsRma.Api.Data;

public static class UiDemoSeed
{
    public static async Task InitializeAsync(WmsDbContext db)
    {
        await SerialDemoSeed.InitializeAsync(db);
        const string marker = "ui-demo-v1";
        if (await db.AuditEvents.AnyAsync(x => x.Actor == marker)) return;
        var now = DateTimeOffset.UtcNow;
        (string Sku, string Name, long Price, long Cost)[] catalog =
        [
        ("DEMO-EAR-001", "Tai nghe Nexus Air", 349000L, 199000L),
        ("DEMO-HOM-014", "Den ban Lumi", 459000L, 260000L),
        ("DEMO-CBL-008", "Cap USB-C 1m", 99000L, 45000L),
        ("DEMO-SPK-004", "Loa Bluetooth S400", 699000L, 390000L),
        ("DEMO-KBD-005", "Ban phim Compact", 890000L, 510000L),
        ("DEMO-MSE-006", "Chuot Wireless", 249000L, 130000L),
        ("DEMO-HUB-007", "Hub USB-C 6 cong", 549000L, 300000L),
        ("DEMO-PWB-009", "Pin du phong 10000", 399000L, 220000L),
        ("DEMO-CAM-010", "Webcam Full HD", 599000L, 340000L),
        ("DEMO-STD-011", "Gia do laptop", 299000L, 160000L),
        ("DEMO-CHR-012", "Sac nhanh 30W", 329000L, 180000L),
        ("DEMO-BAG-013", "Tui chong soc laptop", 199000L, 90000L),
        ];
        for (var i = 0; i < catalog.Length; i++)
        {
            var item = catalog[i]; var location = $"DEMO-{i % 6 + 1:00}";
            if (await db.InventoryBalances.AnyAsync(x => x.Sku == item.Sku && x.Location == location)) continue;
            var onHand = i == 10 ? 4 : i == 11 ? 0 : 100 + i * 10;
            db.InventoryBalances.Add(new InventoryBalance { Sku = item.Sku, Product = item.Name, Location = location, OnHand = onHand, Reserved = 0, Quarantine = i == 3 ? 5 : 0, ReorderLevel = 20 });
            db.StockMovements.Add(new StockMovement { Sku = item.Sku, Location = location, Quantity = onHand, Type = StockMovementType.Receipt, Reference = "UI-DEMO-OPENING-" + i, Reason = "Fictional initial UI demo stock", CreatedAt = now });
        }
        for (var i = 0; i < 8; i++)
        {
            var kind = i < 4 ? WorkKind.Receipt : WorkKind.Delivery;
            db.WorkOrders.Add(new WorkOrder { Code = $"DEMO-WH-{i + 1:000}", Kind = kind,
                Status = i < 4 ? (i % 2 == 0 ? WorkStatus.Scheduled : WorkStatus.QcPending) : WorkStatus.Reserved,
                Partner = i < 4 ? "Nha cung cap Demo " + (i + 1) : "Shop UI Demo", Reference = i < 4 ? $"DEMO-PO-{i + 1:000}" : $"DEMO-SO-{i + 1:000}",
                Owner = "operator", Location = $"DEMO-{i % 6 + 1:00}", Sku = catalog[i].Sku, Quantity = 5 + i, Note = "UI DEMO - fictional pending work, stock not posted", CreatedAt = now.AddDays(-i), UpdatedAt = now });
        }
        for (var i = 0; i < 5; i++)
            db.WorkOrders.Add(new WorkOrder { Code = $"DEMO-RMA-{i + 1:000}", Kind = WorkKind.Rma, Status = WorkStatus.AwaitingReceipt,
                Partner = "Shop UI Demo", Reference = $"DEMO-SO-{i + 1:000}", Owner = "operator", Location = "DEMO-RETURN-QA", Sku = catalog[i].Sku, Quantity = 1,
                ReturnReason = i % 2 == 0 ? "Damaged package - UI demo" : "Wrong variant - UI demo", Note = "UI DEMO - waiting receipt/QC, no stock increase", CreatedAt = now.AddDays(-i), UpdatedAt = now });
        db.AuditEvents.Add(new AuditEvent { Action = "DemoDataSeeded", Actor = marker, Detail = "12 SKUs, 8 warehouse work orders, 5 RMA; existing data preserved" });
        await db.SaveChangesAsync();
    }
}
