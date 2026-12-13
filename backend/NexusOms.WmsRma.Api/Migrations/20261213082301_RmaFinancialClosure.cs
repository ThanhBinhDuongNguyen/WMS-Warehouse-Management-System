using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusOms.WmsRma.Api.Migrations
{
    /// <inheritdoc />
    public partial class RmaFinancialClosure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ExternalRmaId",
                table: "WorkOrders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastQcAt",
                table: "WorkOrders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LastQcStatus",
                table: "WorkOrders",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceivedBy",
                table: "WorkOrders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RmaChannel",
                table: "WorkOrders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RmaClosureId",
                table: "WorkOrders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RmaCurrency",
                table: "WorkOrders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RmaFinancialRequestKey",
                table: "WorkOrders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RmaIdentityEvidenceId",
                table: "WorkOrders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RmaLegalEntityId",
                table: "WorkOrders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RmaOrderLineId",
                table: "WorkOrders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RmaShopId",
                table: "WorkOrders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RefundOutcomes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    WarehouseId = table.Column<string>(type: "TEXT", nullable: false),
                    LegalEntityId = table.Column<string>(type: "TEXT", nullable: false),
                    Channel = table.Column<string>(type: "TEXT", nullable: false),
                    ShopId = table.Column<string>(type: "TEXT", nullable: false),
                    Authority = table.Column<string>(type: "TEXT", nullable: false),
                    ExternalRefundId = table.Column<string>(type: "TEXT", nullable: false),
                    RefundId = table.Column<string>(type: "TEXT", nullable: false),
                    OrderId = table.Column<string>(type: "TEXT", nullable: false),
                    OrderLineId = table.Column<string>(type: "TEXT", nullable: false),
                    ExternalRmaId = table.Column<string>(type: "TEXT", nullable: true),
                    Currency = table.Column<string>(type: "TEXT", nullable: false),
                    AmountMinor = table.Column<long>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    CurrentEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Origin = table.Column<string>(type: "TEXT", nullable: false),
                    RecordedBy = table.Column<string>(type: "TEXT", nullable: false),
                    BoundWorkOrderId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Version = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RefundOutcomes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RefundOutcomes_WorkOrders_BoundWorkOrderId",
                        column: x => x.BoundWorkOrderId,
                        principalTable: "WorkOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RmaClosures",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    WarehouseId = table.Column<string>(type: "TEXT", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RequestId = table.Column<Guid>(type: "TEXT", nullable: true),
                    PayloadHash = table.Column<string>(type: "TEXT", nullable: true),
                    Kind = table.Column<string>(type: "TEXT", nullable: false),
                    PreviousClosureId = table.Column<Guid>(type: "TEXT", nullable: true),
                    OutcomeId = table.Column<Guid>(type: "TEXT", nullable: true),
                    OutcomeEventId = table.Column<Guid>(type: "TEXT", nullable: true),
                    OutcomeAmountMinor = table.Column<long>(type: "INTEGER", nullable: true),
                    ExceptionEvidenceId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ExceptionAuthority = table.Column<string>(type: "TEXT", nullable: true),
                    ExceptionReference = table.Column<string>(type: "TEXT", nullable: true),
                    Reason = table.Column<string>(type: "TEXT", nullable: false),
                    Actor = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RmaClosures", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RmaClosures_WorkOrders_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "WorkOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RmaHandoffs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    WarehouseId = table.Column<string>(type: "TEXT", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RequestKey = table.Column<string>(type: "TEXT", nullable: false),
                    RootRequestKey = table.Column<string>(type: "TEXT", nullable: false),
                    PayloadHash = table.Column<string>(type: "TEXT", nullable: false),
                    SnapshotHash = table.Column<string>(type: "TEXT", nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false),
                    CorrectionOfId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Processor = table.Column<string>(type: "TEXT", nullable: false),
                    Reason = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedBy = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    ProofIdsJson = table.Column<string>(type: "TEXT", nullable: false),
                    ManifestJson = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RmaHandoffs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RmaHandoffs_WorkOrders_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "WorkOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RefundEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    WarehouseId = table.Column<string>(type: "TEXT", nullable: false),
                    OutcomeId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CarrierSource = table.Column<string>(type: "TEXT", nullable: false),
                    MessageId = table.Column<string>(type: "TEXT", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "TEXT", nullable: false),
                    PayloadHash = table.Column<string>(type: "TEXT", nullable: false),
                    Origin = table.Column<string>(type: "TEXT", nullable: false),
                    RecordedBy = table.Column<string>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    AmountMinor = table.Column<long>(type: "INTEGER", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    ResultJson = table.Column<string>(type: "TEXT", nullable: false),
                    RawJson = table.Column<string>(type: "TEXT", nullable: false),
                    EvidenceName = table.Column<string>(type: "TEXT", nullable: true),
                    EvidenceType = table.Column<string>(type: "TEXT", nullable: true),
                    EvidenceHash = table.Column<string>(type: "TEXT", nullable: true),
                    EvidenceContent = table.Column<byte[]>(type: "BLOB", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RefundEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RefundEvents_RefundOutcomes_OutcomeId",
                        column: x => x.OutcomeId,
                        principalTable: "RefundOutcomes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrders_WarehouseId_RmaFinancialRequestKey",
                table: "WorkOrders",
                columns: new[] { "WarehouseId", "RmaFinancialRequestKey" },
                unique: true,
                filter: "\"RmaFinancialRequestKey\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RefundEvents_OutcomeId",
                table: "RefundEvents",
                column: "OutcomeId");

            migrationBuilder.CreateIndex(
                name: "IX_RefundEvents_WarehouseId_CarrierSource_IdempotencyKey",
                table: "RefundEvents",
                columns: new[] { "WarehouseId", "CarrierSource", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RefundEvents_WarehouseId_CarrierSource_MessageId",
                table: "RefundEvents",
                columns: new[] { "WarehouseId", "CarrierSource", "MessageId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RefundOutcomes_BoundWorkOrderId",
                table: "RefundOutcomes",
                column: "BoundWorkOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_RefundOutcomes_WarehouseId_LegalEntityId_Channel_ShopId_Authority_ExternalRefundId",
                table: "RefundOutcomes",
                columns: new[] { "WarehouseId", "LegalEntityId", "Channel", "ShopId", "Authority", "ExternalRefundId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RmaClosures_WarehouseId_RequestId",
                table: "RmaClosures",
                columns: new[] { "WarehouseId", "RequestId" },
                unique: true,
                filter: "\"RequestId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RmaClosures_WorkOrderId",
                table: "RmaClosures",
                column: "WorkOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_RmaHandoffs_WarehouseId_RequestKey",
                table: "RmaHandoffs",
                columns: new[] { "WarehouseId", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RmaHandoffs_WarehouseId_WorkOrderId_SnapshotHash",
                table: "RmaHandoffs",
                columns: new[] { "WarehouseId", "WorkOrderId", "SnapshotHash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RmaHandoffs_WarehouseId_WorkOrderId_Version",
                table: "RmaHandoffs",
                columns: new[] { "WarehouseId", "WorkOrderId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RmaHandoffs_WorkOrderId",
                table: "RmaHandoffs",
                column: "WorkOrderId");
            // Legacy timestamps/receivers are unknown; preserve that rather than inventing audit actors.
            migrationBuilder.Sql("UPDATE WorkOrders SET LastQcStatus = CASE WHEN Status IN (8,10) THEN 8 WHEN Status = 9 THEN 9 ELSE NULL END WHERE Kind = 2");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RefundEvents");

            migrationBuilder.DropTable(
                name: "RmaClosures");

            migrationBuilder.DropTable(
                name: "RmaHandoffs");

            migrationBuilder.DropTable(
                name: "RefundOutcomes");

            migrationBuilder.DropIndex(
                name: "IX_WorkOrders_WarehouseId_RmaFinancialRequestKey",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "ExternalRmaId",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "LastQcAt",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "LastQcStatus",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "ReceivedBy",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "RmaChannel",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "RmaClosureId",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "RmaCurrency",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "RmaFinancialRequestKey",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "RmaIdentityEvidenceId",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "RmaLegalEntityId",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "RmaOrderLineId",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "RmaShopId",
                table: "WorkOrders");
        }
    }
}
