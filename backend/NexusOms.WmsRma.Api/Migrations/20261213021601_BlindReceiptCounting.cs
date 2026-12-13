using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusOms.WmsRma.Api.Migrations
{
    /// <inheritdoc />
    public partial class BlindReceiptCounting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ReceiptCountTolerance",
                table: "WarehousePolicies",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "ReceiptInspections",
                columns: table => new
                {
                    WorkOrderId = table.Column<Guid>(type: "TEXT", nullable: false),
                    WarehouseId = table.Column<string>(type: "TEXT", nullable: false),
                    ExpectedQuantity = table.Column<int>(type: "INTEGER", nullable: false),
                    Tolerance = table.Column<int>(type: "INTEGER", nullable: false),
                    FirstCount = table.Column<int>(type: "INTEGER", nullable: false),
                    FirstBy = table.Column<string>(type: "TEXT", nullable: false),
                    FirstRequestId = table.Column<Guid>(type: "TEXT", nullable: false),
                    FirstHash = table.Column<string>(type: "TEXT", nullable: false),
                    FirstSealIntact = table.Column<bool>(type: "INTEGER", nullable: false),
                    FirstReason = table.Column<string>(type: "TEXT", nullable: false),
                    FirstEvidenceId = table.Column<Guid>(type: "TEXT", nullable: true),
                    FirstAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    SecondCount = table.Column<int>(type: "INTEGER", nullable: true),
                    SecondBy = table.Column<string>(type: "TEXT", nullable: true),
                    SecondRequestId = table.Column<Guid>(type: "TEXT", nullable: true),
                    SecondHash = table.Column<string>(type: "TEXT", nullable: true),
                    SecondSealIntact = table.Column<bool>(type: "INTEGER", nullable: true),
                    SecondReason = table.Column<string>(type: "TEXT", nullable: true),
                    SecondEvidenceId = table.Column<Guid>(type: "TEXT", nullable: true),
                    SecondAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    HoldResolvedBy = table.Column<string>(type: "TEXT", nullable: true),
                    HoldResolution = table.Column<string>(type: "TEXT", nullable: true),
                    HoldEvidenceId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Version = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReceiptInspections", x => x.WorkOrderId);
                    table.ForeignKey(
                        name: "FK_ReceiptInspections_WorkOrders_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "WorkOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.UpdateData(
                table: "WarehousePolicies",
                keyColumns: new[] { "Id", "WarehouseId" },
                keyValues: new object[] { 1, "WH-B" },
                column: "ReceiptCountTolerance",
                value: 0);

            migrationBuilder.UpdateData(
                table: "WarehousePolicies",
                keyColumns: new[] { "Id", "WarehouseId" },
                keyValues: new object[] { 1, "WH-DEMO" },
                column: "ReceiptCountTolerance",
                value: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReceiptInspections");

            migrationBuilder.DropColumn(
                name: "ReceiptCountTolerance",
                table: "WarehousePolicies");
        }
    }
}
