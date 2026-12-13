using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Domain;
using NexusOms.WmsRma.Api.Services;

namespace NexusOms.WmsRma.Tests;

public class InventoryRulesTests
{
    [Fact]
    public async Task Saved_policy_is_returned_after_a_new_context_is_created()
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<NexusOms.WmsRma.Api.Data.WmsDbContext>().UseSqlite(connection).Options;
        await using (var db = new NexusOms.WmsRma.Api.Data.WmsDbContext(options)) {
            await db.Database.MigrateAsync();
            await new WmsService(db).UpdatePolicyAsync(new(9, null, null));
        }
        await using var reloaded = new NexusOms.WmsRma.Api.Data.WmsDbContext(options);
        var controller = new NexusOms.WmsRma.Api.Controllers.WmsController(reloaded, new WmsService(reloaded));
        var result = Assert.IsType<Microsoft.AspNetCore.Mvc.OkObjectResult>(await controller.GetPolicy());
        Assert.Equal(9, System.Text.Json.JsonSerializer.SerializeToElement(result.Value).GetProperty("safetyBuffer").GetInt32());
    }

    [Fact]
    public void Atp_excludes_quarantine_reservations_and_buffer()
    {
        var row = new InventoryBalance { Sku = "SKU-1", Product = "Test", Location = "A-01", OnHand = 20, Reserved = 6, Quarantine = 3 };
        Assert.Equal(9, WmsService.Atp(row, 2));
    }

    [Fact]
    public void Atp_is_never_negative()
    {
        var row = new InventoryBalance { Sku = "SKU-1", Product = "Test", Location = "A-01", OnHand = 2, Reserved = 2, Quarantine = 1 };
        Assert.Equal(0, WmsService.Atp(row, 2));
    }
}
