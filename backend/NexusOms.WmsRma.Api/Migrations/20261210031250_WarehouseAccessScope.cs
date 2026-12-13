using Microsoft.EntityFrameworkCore.Migrations;
#nullable disable
namespace NexusOms.WmsRma.Api.Migrations;
public partial class WarehouseAccessScope : Migration {
 protected override void Up(MigrationBuilder m) {
  m.DropIndex("IX_WorkOrders_Code","WorkOrders");
  m.DropIndex("IX_InventoryBalances_Sku_Location","InventoryBalances");
  foreach(var table in new[]{"WorkOrders","InventoryBalances","StockMovements","AuditEvents","OmsReleases","ReplenishmentRequests"})
   m.AddColumn<string>("WarehouseId",table,"TEXT",nullable:false,defaultValue:"WH-DEMO");
  m.AddColumn<string>("CreatedBy","WorkOrders","TEXT",nullable:false,defaultValue:"");
  m.AddColumn<string>("QcBy","WorkOrders","TEXT",nullable:false,defaultValue:"");
  // SQLite rebuild in explicit order preserves the existing safety buffer and changes the primary key before inserting a second warehouse.
  m.Sql("""
   CREATE TABLE "__WarehousePoliciesScoped" ("WarehouseId" TEXT NOT NULL, "Id" INTEGER NOT NULL, "SafetyBuffer" INTEGER NOT NULL, CONSTRAINT "PK_WarehousePolicies" PRIMARY KEY ("WarehouseId","Id"));
   INSERT INTO "__WarehousePoliciesScoped" ("WarehouseId","Id","SafetyBuffer") SELECT 'WH-DEMO',"Id","SafetyBuffer" FROM "WarehousePolicies";
   DROP TABLE "WarehousePolicies";
   ALTER TABLE "__WarehousePoliciesScoped" RENAME TO "WarehousePolicies";
   INSERT INTO "WarehousePolicies" ("WarehouseId","Id","SafetyBuffer") VALUES ('WH-B',1,2);
   """);
  m.CreateIndex("IX_WorkOrders_WarehouseId_Code","WorkOrders",new[]{"WarehouseId","Code"},unique:true);
  m.CreateIndex("IX_InventoryBalances_WarehouseId_Sku_Location","InventoryBalances",new[]{"WarehouseId","Sku","Location"},unique:true);
 }
 protected override void Down(MigrationBuilder m)=>throw new System.NotSupportedException("A warehouse partition cannot be merged automatically. Restore a verified pre-migration backup.");
}
