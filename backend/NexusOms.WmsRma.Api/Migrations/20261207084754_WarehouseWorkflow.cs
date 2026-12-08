using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusOms.WmsRma.Api.Migrations
{
    /// <inheritdoc />
    public partial class WarehouseWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "StockHold",
                table: "WorkOrders",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "OmsReleases",
                columns: table => new
                {
                    Id = table.Column<string>(type: "TEXT", nullable: false),
                    PayloadHash = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OmsReleases", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OmsReleaseLine",
                columns: table => new
                {
                    ReleaseId = table.Column<string>(type: "TEXT", nullable: false),
                    DemandLineId = table.Column<string>(type: "TEXT", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OmsReleaseLine", x => new { x.ReleaseId, x.DemandLineId });
                    table.ForeignKey(
                        name: "FK_OmsReleaseLine_OmsReleases_ReleaseId",
                        column: x => x.ReleaseId,
                        principalTable: "OmsReleases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_OmsReleaseLine_WorkOrders_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "WorkOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OmsReleaseLine_WorkOrderId",
                table: "OmsReleaseLine",
                column: "WorkOrderId",
                unique: true);

            // Historical versions posted stock at ReadyToPutAway (2) or Packed (5).
            // Only relabel work orders that already posted. Do not touch the ledger.
            migrationBuilder.Sql("UPDATE WorkOrders SET Status = 13 WHERE Kind = 0 AND Status = 2 AND StockPosted = 1");
            migrationBuilder.Sql("UPDATE WorkOrders SET Status = 14 WHERE Kind = 1 AND Status = 5 AND StockPosted = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE WorkOrders SET Status = 2 WHERE Kind = 0 AND Status = 13 AND StockPosted = 1");
            migrationBuilder.Sql("UPDATE WorkOrders SET Status = 5 WHERE Kind = 1 AND Status = 14 AND StockPosted = 1");
            migrationBuilder.DropTable(
                name: "OmsReleaseLine");

            migrationBuilder.DropTable(
                name: "OmsReleases");

            migrationBuilder.DropColumn(
                name: "StockHold",
                table: "WorkOrders");
        }
    }
}
