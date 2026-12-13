using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusOms.WmsRma.Api.Migrations
{
    /// <inheritdoc />
    public partial class WmsOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Cases",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    WarehouseId = table.Column<string>(type: "TEXT", nullable: false),
                    RequestId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PayloadHash = table.Column<string>(type: "TEXT", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Title = table.Column<string>(type: "TEXT", nullable: false),
                    Reason = table.Column<string>(type: "TEXT", nullable: false),
                    Owner = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedBy = table.Column<string>(type: "TEXT", nullable: false),
                    DueAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Cases", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Cases_WorkOrders_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "WorkOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CatalogItems",
                columns: table => new
                {
                    WarehouseId = table.Column<string>(type: "TEXT", nullable: false),
                    Sku = table.Column<string>(type: "TEXT", nullable: false),
                    Product = table.Column<string>(type: "TEXT", nullable: false),
                    Uom = table.Column<string>(type: "TEXT", nullable: false),
                    SerialRequired = table.Column<bool>(type: "INTEGER", nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CatalogItems", x => new { x.WarehouseId, x.Sku });
                });

            migrationBuilder.CreateTable(
                name: "ImportBatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    WarehouseId = table.Column<string>(type: "TEXT", nullable: false),
                    Dataset = table.Column<string>(type: "TEXT", nullable: false),
                    FileName = table.Column<string>(type: "TEXT", nullable: false),
                    Checksum = table.Column<string>(type: "TEXT", nullable: false),
                    RawContent = table.Column<byte[]>(type: "BLOB", nullable: false),
                    RowsJson = table.Column<string>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false),
                    MappingVersion = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedBy = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    CommittedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImportBatches", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SourceAuthorities",
                columns: table => new
                {
                    WarehouseId = table.Column<string>(type: "TEXT", nullable: false),
                    Dataset = table.Column<string>(type: "TEXT", nullable: false),
                    Mode = table.Column<string>(type: "TEXT", nullable: false),
                    Frozen = table.Column<bool>(type: "INTEGER", nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false),
                    MappingVersion = table.Column<int>(type: "INTEGER", nullable: false),
                    Sequence = table.Column<long>(type: "INTEGER", nullable: false),
                    Checkpoint = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SourceAuthorities", x => new { x.WarehouseId, x.Dataset });
                });

            migrationBuilder.CreateTable(
                name: "SourceBindings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    WarehouseId = table.Column<string>(type: "TEXT", nullable: false),
                    Dataset = table.Column<string>(type: "TEXT", nullable: false),
                    Source = table.Column<string>(type: "TEXT", nullable: false),
                    ExternalId = table.Column<string>(type: "TEXT", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PayloadHash = table.Column<string>(type: "TEXT", nullable: true),
                    SourceChangeId = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SourceBindings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SourceBindings_WorkOrders_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "WorkOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SourceChanges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    WarehouseId = table.Column<string>(type: "TEXT", nullable: false),
                    Dataset = table.Column<string>(type: "TEXT", nullable: false),
                    TargetMode = table.Column<string>(type: "TEXT", nullable: false),
                    RequestId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PayloadHash = table.Column<string>(type: "TEXT", nullable: false),
                    Reason = table.Column<string>(type: "TEXT", nullable: false),
                    ProposedBy = table.Column<string>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false),
                    AuthorityVersion = table.Column<int>(type: "INTEGER", nullable: false),
                    Sequence = table.Column<long>(type: "INTEGER", nullable: false),
                    SnapshotJson = table.Column<string>(type: "TEXT", nullable: false),
                    MappingJson = table.Column<string>(type: "TEXT", nullable: false),
                    Checkpoint = table.Column<string>(type: "TEXT", nullable: false),
                    EvidenceName = table.Column<string>(type: "TEXT", nullable: false),
                    EvidenceType = table.Column<string>(type: "TEXT", nullable: false),
                    EvidenceHash = table.Column<string>(type: "TEXT", nullable: false),
                    EvidenceContent = table.Column<byte[]>(type: "BLOB", nullable: false),
                    ReviewedBy = table.Column<string>(type: "TEXT", nullable: true),
                    ReviewReason = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    ActivatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SourceChanges", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CaseActivities",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    WarehouseId = table.Column<string>(type: "TEXT", nullable: false),
                    CaseId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RequestId = table.Column<Guid>(type: "TEXT", nullable: true),
                    PayloadHash = table.Column<string>(type: "TEXT", nullable: true),
                    Action = table.Column<string>(type: "TEXT", nullable: false),
                    Actor = table.Column<string>(type: "TEXT", nullable: false),
                    Note = table.Column<string>(type: "TEXT", nullable: false),
                    Outcome = table.Column<string>(type: "TEXT", nullable: true),
                    EvidenceName = table.Column<string>(type: "TEXT", nullable: true),
                    EvidenceType = table.Column<string>(type: "TEXT", nullable: true),
                    EvidenceHash = table.Column<string>(type: "TEXT", nullable: true),
                    EvidenceContent = table.Column<byte[]>(type: "BLOB", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CaseActivities", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CaseActivities_Cases_CaseId",
                        column: x => x.CaseId,
                        principalTable: "Cases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CaseActivities_CaseId",
                table: "CaseActivities",
                column: "CaseId");

            migrationBuilder.CreateIndex(
                name: "IX_CaseActivities_WarehouseId_CaseId_RequestId",
                table: "CaseActivities",
                columns: new[] { "WarehouseId", "CaseId", "RequestId" },
                unique: true,
                filter: "\"RequestId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Cases_WarehouseId_RequestId",
                table: "Cases",
                columns: new[] { "WarehouseId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Cases_WorkOrderId",
                table: "Cases",
                column: "WorkOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_ImportBatches_WarehouseId_Dataset_Checksum_MappingVersion",
                table: "ImportBatches",
                columns: new[] { "WarehouseId", "Dataset", "Checksum", "MappingVersion" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SourceBindings_WarehouseId_Dataset_Source_ExternalId",
                table: "SourceBindings",
                columns: new[] { "WarehouseId", "Dataset", "Source", "ExternalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SourceBindings_WorkOrderId",
                table: "SourceBindings",
                column: "WorkOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_SourceChanges_WarehouseId_Dataset",
                table: "SourceChanges",
                columns: new[] { "WarehouseId", "Dataset" },
                unique: true,
                filter: "\"Status\" IN ('Frozen','Reconciled','Approved')");

            migrationBuilder.CreateIndex(
                name: "IX_SourceChanges_WarehouseId_RequestId",
                table: "SourceChanges",
                columns: new[] { "WarehouseId", "RequestId" },
                unique: true);
            migrationBuilder.Sql("""
                INSERT INTO CatalogItems (WarehouseId,Sku,Product,Uom,SerialRequired,Version)
                SELECT b.WarehouseId,b.Sku,MAX(b.Product),'EA',
                    MAX(CASE WHEN EXISTS(SELECT 1 FROM SerialStocks s WHERE s.Sku=b.Sku AND s.WarehouseId=b.WarehouseId) THEN 1 ELSE 0 END),1
                FROM InventoryBalances b GROUP BY b.WarehouseId,b.Sku;
                INSERT INTO SourceAuthorities (WarehouseId,Dataset,Mode,Frozen,Version,MappingVersion,Sequence,Checkpoint)
                SELECT DISTINCT WarehouseId,'ReceiptPlans','Connected',0,1,1,0,'Existing H01 authority retained'
                FROM ProcurementReceiptPlans;
                INSERT INTO SourceAuthorities (WarehouseId,Dataset,Mode,Frozen,Version,MappingVersion,Sequence,Checkpoint)
                SELECT DISTINCT WarehouseId,'DeliveryPlans','Connected',0,1,1,0,'Existing H14 authority retained'
                FROM OmsReleases;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CaseActivities");

            migrationBuilder.DropTable(
                name: "CatalogItems");

            migrationBuilder.DropTable(
                name: "ImportBatches");

            migrationBuilder.DropTable(
                name: "SourceAuthorities");

            migrationBuilder.DropTable(
                name: "SourceBindings");

            migrationBuilder.DropTable(
                name: "SourceChanges");

            migrationBuilder.DropTable(
                name: "Cases");
        }
    }
}
