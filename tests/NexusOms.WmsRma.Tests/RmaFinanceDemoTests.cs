using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Domain;
namespace NexusOms.WmsRma.Tests;
public sealed class RmaFinanceDemoTests
{
 [Fact]public async Task DemoRefundSeedIsRepeatableAndDoesNotReceiveGoodsOrPostMovements(){await using var connection=new SqliteConnection("Data Source=:memory:");await connection.OpenAsync();await using var db=new WmsDbContext(new DbContextOptionsBuilder<WmsDbContext>().UseSqlite(connection).Options);await db.Database.MigrateAsync();db.InventoryBalances.Add(new InventoryBalance{Sku="NXS-CBL-008",Product="Demo cable",Location="OPENING"});await db.SaveChangesAsync();var config=new ConfigurationBuilder().Build();await RmaFinanceDemoSeed.InitializeAsync(db,config);await RmaFinanceDemoSeed.InitializeAsync(db,config);var work=await db.WorkOrders.SingleAsync();Assert.Equal(WorkStatus.AwaitingReceipt,work.Status);Assert.Null(work.RmaClosureId);Assert.Equal(1,await db.RefundOutcomes.CountAsync());Assert.Equal(1,await db.RefundEvents.CountAsync());Assert.Equal(0,await db.StockMovements.CountAsync());Assert.All(await db.InventoryBalances.ToListAsync(),x=>{Assert.Equal(0,x.OnHand);Assert.Equal(0,x.Quarantine);});Assert.StartsWith("%PDF-",System.Text.Encoding.ASCII.GetString((await db.WorkOrderEvidence.SingleAsync()).Content));}
}
