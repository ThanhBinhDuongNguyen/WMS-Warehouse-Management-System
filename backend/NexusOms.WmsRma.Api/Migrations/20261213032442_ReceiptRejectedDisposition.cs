using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusOms.WmsRma.Api.Migrations
{
    /// <inheritdoc />
    public partial class ReceiptRejectedDisposition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RejectedDisposedAt",
                table: "ReceiptInspections",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectedDisposedBy",
                table: "ReceiptInspections",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectedDisposition",
                table: "ReceiptInspections",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RejectedEvidenceId",
                table: "ReceiptInspections",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RejectedQuantity",
                table: "ReceiptInspections",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectedReason",
                table: "ReceiptInspections",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RejectedDisposedAt",
                table: "ReceiptInspections");

            migrationBuilder.DropColumn(
                name: "RejectedDisposedBy",
                table: "ReceiptInspections");

            migrationBuilder.DropColumn(
                name: "RejectedDisposition",
                table: "ReceiptInspections");

            migrationBuilder.DropColumn(
                name: "RejectedEvidenceId",
                table: "ReceiptInspections");

            migrationBuilder.DropColumn(
                name: "RejectedQuantity",
                table: "ReceiptInspections");

            migrationBuilder.DropColumn(
                name: "RejectedReason",
                table: "ReceiptInspections");
        }
    }
}
