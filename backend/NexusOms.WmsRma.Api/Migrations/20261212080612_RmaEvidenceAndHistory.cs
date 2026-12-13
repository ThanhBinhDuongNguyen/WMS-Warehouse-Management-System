using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusOms.WmsRma.Api.Migrations
{
    /// <inheritdoc />
    public partial class RmaEvidenceAndHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "WorkOrderId",
                table: "AuditEvents",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WorkOrderEvidence",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    WarehouseId = table.Column<string>(type: "TEXT", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "TEXT", nullable: false),
                    FileName = table.Column<string>(type: "TEXT", nullable: false),
                    ContentType = table.Column<string>(type: "TEXT", nullable: false),
                    Content = table.Column<byte[]>(type: "BLOB", nullable: false),
                    Sha256 = table.Column<string>(type: "TEXT", nullable: false),
                    UploadedBy = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkOrderEvidence", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WorkOrderEvidence_WorkOrders_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "WorkOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_WorkOrderId",
                table: "AuditEvents",
                column: "WorkOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrderEvidence_WorkOrderId_Sha256",
                table: "WorkOrderEvidence",
                columns: new[] { "WorkOrderId", "Sha256" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_AuditEvents_WorkOrders_WorkOrderId",
                table: "AuditEvents",
                column: "WorkOrderId",
                principalTable: "WorkOrders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AuditEvents_WorkOrders_WorkOrderId",
                table: "AuditEvents");

            migrationBuilder.DropTable(
                name: "WorkOrderEvidence");

            migrationBuilder.DropIndex(
                name: "IX_AuditEvents_WorkOrderId",
                table: "AuditEvents");

            migrationBuilder.DropColumn(
                name: "WorkOrderId",
                table: "AuditEvents");
        }
    }
}
