using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Contracts;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Domain;
using NexusOms.WmsRma.Api.Services;

namespace NexusOms.WmsRma.Tests;

public class ReplenishmentFlowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Proposal_receipt_and_stock_remain_consistent(bool cancel)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<WmsDbContext>().UseSqlite(connection).Options;
        await using var db = new WmsDbContext(options);
        await db.Database.MigrateAsync();
        db.InventoryBalances.Add(new InventoryBalance { Sku = "TEST", Product = "Test", Location = "A", OnHand = 10 });
        await db.SaveChangesAsync();
        var service = new WmsService(db);
        var proposal = await service.CreateReplenishmentAsync(new("TEST", 5));
        await service.SubmitReplenishmentAsync(proposal.Id);
        await service.SubmitReplenishmentAsync(proposal.Id);
        Assert.Equal(1, await db.WorkOrders.CountAsync());
        var receipt = await db.WorkOrders.SingleAsync();
        Assert.Equal(receipt.Id, proposal.ReceiptWorkOrderId);
        Assert.Equal(proposal.Id, receipt.ReplenishmentRequestId);
        if (cancel)
        {
            await service.TransitionAsync(receipt.Id, new(WorkStatus.Cancelled, Reason: "Supplier cancelled"));
            Assert.Equal(ReplenishmentStatus.Cancelled, proposal.Status);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.TransitionAsync(receipt.Id, new(WorkStatus.QcPending)));
        }
        else
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.TransitionAsync(receipt.Id, new(WorkStatus.ReadyToPutAway)));
            await service.TransitionAsync(receipt.Id, new(WorkStatus.QcPending));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.TransitionAsync(receipt.Id, new(WorkStatus.ReadyToPutAway)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.VerifyScanAsync(receipt.Id, "BARCODE-OTHER"));
            await service.RecordReceiptCountAsync(receipt.Id,new(1,5,true,"Locked count sheet",null,Guid.NewGuid(),0));
            await service.VerifyScanAsync(receipt.Id, "TEST");
            await service.TransitionAsync(receipt.Id, new(WorkStatus.ReadyToPutAway,CountedQuantity:5,RejectedQuantity:0));
            await service.TransitionAsync(receipt.Id, new(WorkStatus.ReadyToPutAway,CountedQuantity:5,RejectedQuantity:0));
            Assert.Equal(ReplenishmentStatus.Submitted, proposal.Status);
            Assert.Equal(15, (await db.InventoryBalances.SingleAsync()).OnHand);
            Assert.Equal(5, (await db.InventoryBalances.SingleAsync()).Quarantine);
            await service.TransitionAsync(receipt.Id, new(WorkStatus.PutAway));
            await service.TransitionAsync(receipt.Id, new(WorkStatus.PutAway));
            Assert.Equal(ReplenishmentStatus.Closed, proposal.Status);
            Assert.Equal(2, await db.StockMovements.CountAsync());
            Assert.Equal(0, (await db.InventoryBalances.SingleAsync()).Quarantine);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.TransitionAsync(receipt.Id, new(WorkStatus.Cancelled, Reason: "Too late")));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateAsync(receipt.Id, new("P", "R", "U", "A", "TEST", 9, null, null, null)));
        }
        db.ChangeTracker.Clear();
        Assert.Equal(cancel ? 10 : 15, (await db.InventoryBalances.SingleAsync()).OnHand);
        Assert.Equal(cancel ? ReplenishmentStatus.Cancelled : ReplenishmentStatus.Closed, (await db.ReplenishmentRequests.SingleAsync()).Status);
    }
}
