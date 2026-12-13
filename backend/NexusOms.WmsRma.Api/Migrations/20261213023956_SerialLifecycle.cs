using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusOms.WmsRma.Api.Migrations
{
    /// <inheritdoc />
    public partial class SerialLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ScannedSerialsJson",
                table: "WorkOrders",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "SerialIssue",
                table: "WorkOrders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SerialRequired",
                table: "WorkOrders",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "SerialStocks",
                columns: table => new
                {
                    SerialKey = table.Column<string>(type: "TEXT", nullable: false),
                    WarehouseId = table.Column<string>(type: "TEXT", nullable: false),
                    Sku = table.Column<string>(type: "TEXT", nullable: false),
                    Location = table.Column<string>(type: "TEXT", nullable: false),
                    State = table.Column<string>(type: "TEXT", nullable: false),
                    ActiveWorkOrderId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ReceiptWorkOrderId = table.Column<Guid>(type: "TEXT", nullable: true),
                    LastDeliveryWorkOrderId = table.Column<Guid>(type: "TEXT", nullable: true),
                    LastDeliveryReference = table.Column<string>(type: "TEXT", nullable: true),
                    Version = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SerialStocks", x => x.SerialKey);
                });

            migrationBuilder.CreateTable(
                name: "SerialTraces",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    WarehouseId = table.Column<string>(type: "TEXT", nullable: false),
                    SerialKey = table.Column<string>(type: "TEXT", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Reference = table.Column<string>(type: "TEXT", nullable: false),
                    Action = table.Column<string>(type: "TEXT", nullable: false),
                    Actor = table.Column<string>(type: "TEXT", nullable: false),
                    Detail = table.Column<string>(type: "TEXT", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SerialTraces", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SerialTraces_WarehouseId_SerialKey",
                table: "SerialTraces",
                columns: new[] { "WarehouseId", "SerialKey" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SerialStocks");

            migrationBuilder.DropTable(
                name: "SerialTraces");

            migrationBuilder.DropColumn(
                name: "ScannedSerialsJson",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "SerialIssue",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "SerialRequired",
                table: "WorkOrders");
        }
    }
}
