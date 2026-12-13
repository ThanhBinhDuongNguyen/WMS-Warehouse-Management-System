using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusOms.WmsRma.Api.Migrations
{
    /// <inheritdoc />
    public partial class InventoryCompensation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CorrectionOfMovementId",
                table: "InventoryChanges",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_InventoryChanges_WarehouseId_CorrectionOfMovementId",
                table: "InventoryChanges",
                columns: new[] { "WarehouseId", "CorrectionOfMovementId" },
                unique: true,
                filter: "\"CorrectionOfMovementId\" IS NOT NULL AND \"Status\" <> 'Rejected'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_InventoryChanges_WarehouseId_CorrectionOfMovementId",
                table: "InventoryChanges");

            migrationBuilder.DropColumn(
                name: "CorrectionOfMovementId",
                table: "InventoryChanges");
        }
    }
}
