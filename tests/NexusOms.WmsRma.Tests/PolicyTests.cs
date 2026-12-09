using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Contracts;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Domain;
using NexusOms.WmsRma.Api.Services;

namespace NexusOms.WmsRma.Tests;

public sealed class PolicyTests
{
    [Fact]
    public async Task Inventory_policy_is_persisted_and_rejects_invalid_scope_or_negative_values()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<WmsDbContext>().UseSqlite(connection).Options;
        await using (var db = new WmsDbContext(options))
        {
            await db.Database.MigrateAsync();
            db.InventoryBalances.Add(new InventoryBalance { Sku = "SKU-1", Product = "Sample", Location = "A-01", OnHand = 20, ReorderLevel = 4 });
            await db.SaveChangesAsync();
            var service = new WmsService(db);
            Assert.Equal(2, await service.SafetyBufferAsync());
            await service.UpdatePolicyAsync(new PolicyRequest(5, "SKU-1", 8, "A-01"));
            Assert.Equal(5, await service.SafetyBufferAsync());
            Assert.Equal(8, (await db.InventoryBalances.SingleAsync()).ReorderLevel);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdatePolicyAsync(new PolicyRequest(-1, null, null)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdatePolicyAsync(new PolicyRequest(2, "MISSING", 9, "A-01")));
        }

        await using var reloaded = new WmsDbContext(options);
        Assert.Equal(5, await new WmsService(reloaded).SafetyBufferAsync());
        Assert.Equal(8, (await reloaded.InventoryBalances.SingleAsync()).ReorderLevel);
    }
}
