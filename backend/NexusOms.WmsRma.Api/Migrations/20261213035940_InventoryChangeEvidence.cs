using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusOms.WmsRma.Api.Migrations
{
    /// <inheritdoc />
    public partial class InventoryChangeEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "EvidenceContent",
                table: "InventoryChanges",
                type: "BLOB",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EvidenceContentType",
                table: "InventoryChanges",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EvidenceFileName",
                table: "InventoryChanges",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EvidenceSha256",
                table: "InventoryChanges",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EvidenceContent",
                table: "InventoryChanges");

            migrationBuilder.DropColumn(
                name: "EvidenceContentType",
                table: "InventoryChanges");

            migrationBuilder.DropColumn(
                name: "EvidenceFileName",
                table: "InventoryChanges");

            migrationBuilder.DropColumn(
                name: "EvidenceSha256",
                table: "InventoryChanges");
        }
    }
}
