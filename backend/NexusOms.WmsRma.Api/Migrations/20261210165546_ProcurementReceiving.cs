using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusOms.WmsRma.Api.Migrations
{
    /// <inheritdoc />
    public partial class ProcurementReceiving : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ProcurementExpectedQuantity",
                table: "WorkOrders",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProcurementLineId",
                table: "WorkOrders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ProcurementParentWorkOrderId",
                table: "WorkOrders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ProcurementPlanId",
                table: "WorkOrders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProcurementQcDelivery",
                table: "WorkOrders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ProcurementSerialRequired",
                table: "WorkOrders",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "ProcurementQcOutbox",
                columns: table => new
                {
                    WorkOrderId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MessageId = table.Column<string>(type: "TEXT", nullable: false),
                    CorrelationId = table.Column<string>(type: "TEXT", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "TEXT", nullable: false),
                    PayloadJson = table.Column<string>(type: "TEXT", nullable: false),
                    Attempts = table.Column<int>(type: "INTEGER", nullable: false),
                    NextAttemptTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    LeaseUntilTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    LastError = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProcurementQcOutbox", x => x.WorkOrderId);
                    table.ForeignKey(
                        name: "FK_ProcurementQcOutbox_WorkOrders_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "WorkOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProcurementReceiptPlans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LegalEntityId = table.Column<string>(type: "TEXT", nullable: false),
                    WarehouseId = table.Column<string>(type: "TEXT", nullable: false),
                    PurchaseOrderId = table.Column<string>(type: "TEXT", nullable: false),
                    PurchaseOrderVersion = table.Column<int>(type: "INTEGER", nullable: false),
                    PayloadHash = table.Column<string>(type: "TEXT", nullable: false),
                    CorrelationId = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProcurementReceiptPlans", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrders_ProcurementParentWorkOrderId",
                table: "WorkOrders",
                column: "ProcurementParentWorkOrderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrders_ProcurementPlanId_ProcurementLineId",
                table: "WorkOrders",
                columns: new[] { "ProcurementPlanId", "ProcurementLineId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProcurementQcOutbox_Status_NextAttemptTicks",
                table: "ProcurementQcOutbox",
                columns: new[] { "Status", "NextAttemptTicks" });

            migrationBuilder.CreateIndex(
                name: "IX_ProcurementReceiptPlans_LegalEntityId_WarehouseId_PurchaseOrderId",
                table: "ProcurementReceiptPlans",
                columns: new[] { "LegalEntityId", "WarehouseId", "PurchaseOrderId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_WorkOrders_ProcurementReceiptPlans_ProcurementPlanId",
                table: "WorkOrders",
                column: "ProcurementPlanId",
                principalTable: "ProcurementReceiptPlans",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_WorkOrders_ProcurementReceiptPlans_ProcurementPlanId",
                table: "WorkOrders");

            migrationBuilder.DropTable(
                name: "ProcurementQcOutbox");

            migrationBuilder.DropTable(
                name: "ProcurementReceiptPlans");

            migrationBuilder.DropIndex(
                name: "IX_WorkOrders_ProcurementParentWorkOrderId",
                table: "WorkOrders");

            migrationBuilder.DropIndex(
                name: "IX_WorkOrders_ProcurementPlanId_ProcurementLineId",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "ProcurementExpectedQuantity",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "ProcurementLineId",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "ProcurementParentWorkOrderId",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "ProcurementPlanId",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "ProcurementQcDelivery",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "ProcurementSerialRequired",
                table: "WorkOrders");
        }
    }
}
