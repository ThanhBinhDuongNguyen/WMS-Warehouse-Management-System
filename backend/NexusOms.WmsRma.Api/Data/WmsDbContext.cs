using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Domain;

namespace NexusOms.WmsRma.Api.Data;

public class WmsDbContext(DbContextOptions<WmsDbContext> options) : DbContext(options)
{
    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();
    public DbSet<InventoryBalance> InventoryBalances => Set<InventoryBalance>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<WarehousePolicy> WarehousePolicies => Set<WarehousePolicy>();
    public DbSet<ReplenishmentRequest> ReplenishmentRequests => Set<ReplenishmentRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WorkOrder>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<InventoryBalance>().HasIndex(x => new { x.Sku, x.Location }).IsUnique();
        modelBuilder.Entity<WarehousePolicy>().HasData(new WarehousePolicy());
    }
}
