using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Contracts;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Domain;
using NexusOms.WmsRma.Api.Services;

namespace NexusOms.WmsRma.Tests;

public sealed class WarehouseWorkflowTests
{
    [Fact]
    public async Task Release_is_atomic_and_retry_safe_and_only_handover_decrements_stock()
    {
        await using var connection = await OpenAsync();
        var options = new DbContextOptionsBuilder<WmsDbContext>().UseSqlite(connection).Options;
        await using (var db = new WmsDbContext(options))
        {
            await db.Database.MigrateAsync();
            db.SourceAuthorities.Add(new SourceAuthority{Dataset="DeliveryPlans",Mode="Connected"});
            db.InventoryBalances.AddRange(
                new InventoryBalance { Sku = "TEST", Product = "Sample", Location = "A", OnHand = 10 },
                new InventoryBalance { Sku = "TEST", Product = "Sample", Location = "B", OnHand = 20 });
            await db.SaveChangesAsync();
        }

        var command = new OmsReleaseCommand("WH", Guid.NewGuid().ToString("N"), 1, "ORDER",
            [new("LINE1", "TEST", "A", 6), new("LINE2", "TEST", "B", 19)]);
        await using (var db = new WmsDbContext(options))
        {
            var service = new WmsService(db);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ImportOmsReleaseAsync(command));
        }
        await using (var db = new WmsDbContext(options))
        {
            Assert.Empty(await db.WorkOrders.ToListAsync());
            Assert.All(await db.InventoryBalances.ToListAsync(), row => Assert.Equal(0, row.Reserved));
            var service = new WmsService(db);
            command = command with { Lines = [command.Lines[0], command.Lines[1] with { Qty = 3 }] };
            var first = await service.ImportOmsReleaseAsync(command);
            var repeated = await service.ImportOmsReleaseAsync(command with { Lines = command.Lines.Reverse().ToArray() });
            Assert.Equal(first.Lines.Select(x => x.WorkOrderId), repeated.Lines.Select(x => x.WorkOrderId));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ImportOmsReleaseAsync(command with { DemandId = "different" }));
            var binA = await db.InventoryBalances.SingleAsync(x => x.Location == "A");
            var binB = await db.InventoryBalances.SingleAsync(x => x.Location == "B");
            Assert.Equal((10, 6), (binA.OnHand, binA.Reserved));
            Assert.Equal((20, 3), (binB.OnHand, binB.Reserved));
            var id = first.Lines[0].WorkOrderId;
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.TransitionAsync(id, new(WorkStatus.HandedOver)));
            await service.TransitionAsync(id, new(WorkStatus.Picking));
            await service.VerifyScanAsync(id, "TEST");
            await service.TransitionAsync(id, new(WorkStatus.Packed));
            Assert.Equal((10, 6), (binA.OnHand, binA.Reserved));
            await service.TransitionAsync(id, new(WorkStatus.HandedOver));
            await service.TransitionAsync(id, new(WorkStatus.HandedOver));
            Assert.Equal((4, 0), (binA.OnHand, binA.Reserved));
            await service.TransitionAsync(first.Lines[1].WorkOrderId, new(WorkStatus.Cancelled, Reason: "Cancelled before handover"));
            Assert.Equal((20, 0), (binB.OnHand, binB.Reserved));
            Assert.Single(await db.StockMovements.ToListAsync());
        }
    }

    [Fact]
    public async Task Return_goes_to_quarantine_until_qc_and_moves_only_the_matching_bin()
    {
        await using var connection = await OpenAsync();
        var options = new DbContextOptionsBuilder<WmsDbContext>().UseSqlite(connection).Options;
        await using var db = new WmsDbContext(options);
        await db.Database.MigrateAsync();
        var binA = new InventoryBalance { Sku = "TEST", Product = "Sample", Location = "A", OnHand = 10 };
        var binB = new InventoryBalance { Sku = "TEST", Product = "Sample", Location = "B", OnHand = 20 };
        db.InventoryBalances.AddRange(binA, binB);
        await db.SaveChangesAsync();
        var service = new WmsService(db);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.AdjustAsync(new("TEST", 1, "ambiguous")));
        var returned = await service.CreateAsync(new(WorkKind.Rma, "Customer", "ORDER", "QC", "B", "TEST", 2, null));
        await service.TransitionAsync(returned.Id, new(WorkStatus.PhysicallyReceived));
        Assert.Equal((22, 2), (binB.OnHand, binB.Quarantine));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.TransitionAsync(returned.Id, new(WorkStatus.Restocked, RmaDisposition.Restock)));
        await service.TransitionAsync(returned.Id, new(WorkStatus.QcAccepted));
        await service.TransitionAsync(returned.Id, new(WorkStatus.Restocked, RmaDisposition.Restock));
        Assert.Equal((22, 0), (binB.OnHand, binB.Quarantine));
        Assert.Equal(10, binA.OnHand);
    }

    private static async Task<SqliteConnection> OpenAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        return connection;
    }

    [Fact]
    public async Task Concurrent_dispatches_cannot_reserve_the_same_units()
    {
        var directory = Directory.CreateTempSubdirectory("wms-reservation-");
        var path = Path.Combine(directory.FullName, "race.db");
        var options = new DbContextOptionsBuilder<WmsDbContext>()
            .UseSqlite(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString())
            .Options;
        try
        {
            await using (var db = new WmsDbContext(options))
            {
                await db.Database.MigrateAsync();
                db.SourceAuthorities.Add(new SourceAuthority{Dataset="DeliveryPlans",Mode="Connected"});
                db.InventoryBalances.Add(new InventoryBalance { Sku = "RACE", Product = "Test", Location = "A", OnHand = 8 });
                await db.SaveChangesAsync();
            }

            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task<bool> DispatchAsync(string demand)
            {
                await start.Task;
                await using var db = new WmsDbContext(options);
                var service = new WmsService(db);
                try
                {
                    await service.ImportOmsReleaseAsync(new("WH", Guid.NewGuid().ToString("N"), 1, demand,
                        [new("LINE", "RACE", "A", 5)]));
                    return true;
                }
                catch (InvalidOperationException error) when (error.Message.StartsWith("Tồn khả dụng không đủ", StringComparison.Ordinal))
                {
                    return false;
                }
            }
            var attempts = new[] { DispatchAsync("A"), DispatchAsync("B") };
            start.SetResult();
            Assert.Single((await Task.WhenAll(attempts)).Where(x => x));
            await using var check = new WmsDbContext(options);
            Assert.Equal(5, (await check.InventoryBalances.SingleAsync()).Reserved);
            Assert.Equal(1, await check.WorkOrders.CountAsync());
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            directory.Delete();
        }
    }
}
