using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Domain;

namespace NexusOms.WmsRma.Api.Data;

public class WmsDbContext(DbContextOptions<WmsDbContext> options, IHttpContextAccessor? accessor = null) : DbContext(options)
{
    bool Managed => accessor?.HttpContext?.User.HasClaim(x=>x.Type=="access_account")==true;
    public bool ViewReceipts => !Managed || accessor!.HttpContext!.User.HasClaim("access_view","receipts");
    public bool ViewDeliveries => !Managed || accessor!.HttpContext!.User.HasClaim("access_view","deliveries");
    public bool ViewReturns => !Managed || accessor!.HttpContext!.User.HasClaim("access_view","rma");
    public string? IntegrationWarehouse { get; set; }
    public string CurrentWarehouse => IntegrationWarehouse ?? accessor?.HttpContext?.Items["wms.integration.warehouse"] as string ?? accessor?.HttpContext?.User.FindFirst("warehouse")?.Value ?? "WH-DEMO";
    private void GuardWarehouse() {
        foreach(var entry in ChangeTracker.Entries<IWarehouseRecord>()) {
            if(entry.State==EntityState.Added) entry.Entity.WarehouseId=CurrentWarehouse;
            else if(entry.State is EntityState.Modified or EntityState.Deleted)
                if(entry.Entity.WarehouseId!=CurrentWarehouse || entry.OriginalValues.GetValue<string>("WarehouseId")!=CurrentWarehouse)
                    throw new UnauthorizedAccessException("Không thể ghi dữ liệu của kho khác.");
        }
    }
    public override int SaveChanges(bool acceptAllChangesOnSuccess) { GuardWarehouse();return base.SaveChanges(acceptAllChangesOnSuccess); }
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess,CancellationToken cancellationToken=default) { GuardWarehouse();return base.SaveChangesAsync(acceptAllChangesOnSuccess,cancellationToken); }
    public DbSet<RefundOutcome> RefundOutcomes => Set<RefundOutcome>();
    public DbSet<RefundOutcomeEvent> RefundEvents => Set<RefundOutcomeEvent>();
    public DbSet<RmaHandoff> RmaHandoffs => Set<RmaHandoff>();
    public DbSet<RmaClosure> RmaClosures => Set<RmaClosure>();
    public DbSet<WmsCatalogItem> CatalogItems => Set<WmsCatalogItem>();
    public DbSet<SourceAuthority> SourceAuthorities => Set<SourceAuthority>();
    public DbSet<SourceBinding> SourceBindings => Set<SourceBinding>();
    public DbSet<SourceChange> SourceChanges => Set<SourceChange>();
    public DbSet<WmsImportBatch> ImportBatches => Set<WmsImportBatch>();
    public DbSet<WmsCase> Cases => Set<WmsCase>();
    public DbSet<WmsCaseActivity> CaseActivities => Set<WmsCaseActivity>();
    public DbSet<QcCorrection> QcCorrections => Set<QcCorrection>();
    public DbSet<SerialStock> SerialStocks => Set<SerialStock>();
    public DbSet<SerialTrace> SerialTraces => Set<SerialTrace>();
    public DbSet<ReceiptInspection> ReceiptInspections => Set<ReceiptInspection>();
    public DbSet<InventoryChange> InventoryChanges => Set<InventoryChange>();
    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();
    public DbSet<InventoryBalance> InventoryBalances => Set<InventoryBalance>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<WorkOrderEvidence> WorkOrderEvidence => Set<WorkOrderEvidence>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<WarehousePolicy> WarehousePolicies => Set<WarehousePolicy>();
    public DbSet<ReplenishmentRequest> ReplenishmentRequests => Set<ReplenishmentRequest>();
    public DbSet<OmsRelease> OmsReleases => Set<OmsRelease>();
    public DbSet<ProcurementReceiptPlan> ProcurementReceiptPlans => Set<ProcurementReceiptPlan>();
    public DbSet<ProcurementPlanChange> ProcurementPlanChanges => Set<ProcurementPlanChange>();
    public DbSet<ProcurementQcOutbox> ProcurementQcOutbox => Set<ProcurementQcOutbox>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RefundOutcome>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<RefundOutcome>().Property(x=>x.Version).IsConcurrencyToken();
        modelBuilder.Entity<RefundOutcome>().HasIndex(x=>new{x.WarehouseId,x.LegalEntityId,x.Channel,x.ShopId,x.Authority,x.ExternalRefundId}).IsUnique();
        modelBuilder.Entity<RefundOutcome>().HasOne<WorkOrder>().WithMany().HasForeignKey(x=>x.BoundWorkOrderId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<RefundOutcomeEvent>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<RefundOutcomeEvent>().HasIndex(x=>new{x.WarehouseId,x.CarrierSource,x.MessageId}).IsUnique();
        modelBuilder.Entity<RefundOutcomeEvent>().HasIndex(x=>new{x.WarehouseId,x.CarrierSource,x.IdempotencyKey}).IsUnique();
        modelBuilder.Entity<RefundOutcomeEvent>().HasOne<RefundOutcome>().WithMany().HasForeignKey(x=>x.OutcomeId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<RmaHandoff>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<RmaHandoff>().HasIndex(x=>new{x.WarehouseId,x.RequestKey}).IsUnique();
        modelBuilder.Entity<RmaHandoff>().HasIndex(x=>new{x.WarehouseId,x.WorkOrderId,x.Version}).IsUnique();
        modelBuilder.Entity<RmaHandoff>().HasIndex(x=>new{x.WarehouseId,x.WorkOrderId,x.SnapshotHash}).IsUnique();
        modelBuilder.Entity<RmaHandoff>().HasOne<WorkOrder>().WithMany().HasForeignKey(x=>x.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<RmaClosure>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<RmaClosure>().HasIndex(x=>new{x.WarehouseId,x.RequestId}).IsUnique().HasFilter("\"RequestId\" IS NOT NULL");
        modelBuilder.Entity<RmaClosure>().HasOne<WorkOrder>().WithMany().HasForeignKey(x=>x.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<WorkOrder>().HasIndex(x=>new{x.WarehouseId,x.RmaFinancialRequestKey}).IsUnique().HasFilter("\"RmaFinancialRequestKey\" IS NOT NULL");
        modelBuilder.Entity<WmsCatalogItem>().HasKey(x=>new{x.WarehouseId,x.Sku});
        modelBuilder.Entity<WmsCatalogItem>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<WmsCatalogItem>().Property(x=>x.Version).IsConcurrencyToken();
        modelBuilder.Entity<SourceAuthority>().HasKey(x=>new{x.WarehouseId,x.Dataset});
        modelBuilder.Entity<SourceAuthority>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<SourceAuthority>().Property(x=>x.Version).IsConcurrencyToken();
        modelBuilder.Entity<SourceAuthority>().Property(x=>x.Sequence).IsConcurrencyToken();
        modelBuilder.Entity<SourceBinding>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<SourceBinding>().HasIndex(x=>new{x.WarehouseId,x.Dataset,x.Source,x.ExternalId}).IsUnique();
        modelBuilder.Entity<SourceBinding>().HasOne<WorkOrder>().WithMany().HasForeignKey(x=>x.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SourceChange>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<SourceChange>().Property(x=>x.Version).IsConcurrencyToken();
        modelBuilder.Entity<SourceChange>().HasIndex(x=>new{x.WarehouseId,x.RequestId}).IsUnique();
        modelBuilder.Entity<SourceChange>().HasIndex(x=>new{x.WarehouseId,x.Dataset}).IsUnique().HasFilter("\"Status\" IN ('Frozen','Reconciled','Approved')");
        modelBuilder.Entity<WmsImportBatch>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<WmsImportBatch>().Property(x=>x.Version).IsConcurrencyToken();
        modelBuilder.Entity<WmsImportBatch>().HasIndex(x=>new{x.WarehouseId,x.Dataset,x.Checksum,x.MappingVersion}).IsUnique();
        modelBuilder.Entity<WmsCase>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<WmsCase>().HasIndex(x=>new{x.WarehouseId,x.RequestId}).IsUnique();
        modelBuilder.Entity<WmsCase>().Property(x=>x.Version).IsConcurrencyToken();
        modelBuilder.Entity<WmsCase>().HasOne<WorkOrder>().WithMany().HasForeignKey(x=>x.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<WmsCaseActivity>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<WmsCaseActivity>().HasIndex(x=>new{x.WarehouseId,x.CaseId,x.RequestId}).IsUnique().HasFilter("\"RequestId\" IS NOT NULL");
        modelBuilder.Entity<WmsCaseActivity>().HasOne<WmsCase>().WithMany().HasForeignKey(x=>x.CaseId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<QcCorrection>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<QcCorrection>().Property(x=>x.Version).IsConcurrencyToken();
        modelBuilder.Entity<QcCorrection>().HasIndex(x=>new{x.WarehouseId,x.RequestId}).IsUnique();
        modelBuilder.Entity<QcCorrection>().HasIndex(x=>new{x.WarehouseId,x.WorkOrderId}).IsUnique().HasFilter("\"Status\" = 'PendingApproval'");
        modelBuilder.Entity<QcCorrection>().HasOne<WorkOrder>().WithMany().HasForeignKey(x=>x.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<WorkOrder>().Property(x=>x.ScannedSerialsJson).HasDefaultValue("[]");
        modelBuilder.Entity<SerialStock>().HasKey(x=>x.SerialKey);
        modelBuilder.Entity<SerialStock>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<SerialStock>().Property(x=>x.Version).IsConcurrencyToken();
        modelBuilder.Entity<SerialTrace>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<SerialTrace>().HasIndex(x=>new{x.WarehouseId,x.SerialKey});
        modelBuilder.Entity<ReceiptInspection>().HasKey(x=>x.WorkOrderId);
        modelBuilder.Entity<ReceiptInspection>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<ReceiptInspection>().Property(x=>x.Version).IsConcurrencyToken();
        modelBuilder.Entity<ReceiptInspection>().HasOne(x=>x.WorkOrder).WithOne(x=>x.Inspection).HasForeignKey<ReceiptInspection>(x=>x.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<InventoryChange>().HasIndex(x=>new{x.WarehouseId,x.CorrectionOfMovementId}).IsUnique().HasFilter("\"CorrectionOfMovementId\" IS NOT NULL AND \"Status\" <> 'Rejected'");
        modelBuilder.Entity<InventoryChange>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<InventoryChange>().Property(x=>x.Version).IsConcurrencyToken();
        modelBuilder.Entity<InventoryChange>().HasIndex(x=>new{x.WarehouseId,x.RequestId}).IsUnique();
        modelBuilder.Entity<WorkOrder>().HasIndex(x => new { x.WarehouseId, x.Code }).IsUnique();
        modelBuilder.Entity<InventoryBalance>().HasIndex(x => new { x.WarehouseId, x.Sku, x.Location }).IsUnique();
        modelBuilder.Entity<WarehousePolicy>().HasKey(x=>new{x.WarehouseId,x.Id});
        modelBuilder.Entity<WarehousePolicy>().HasData(new WarehousePolicy(),new WarehousePolicy{WarehouseId="WH-B"});
        modelBuilder.Entity<WorkOrder>().Property(x=>x.UpdatedAt).IsConcurrencyToken();
        modelBuilder.Entity<WorkOrder>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse&&((x.Kind==WorkKind.Receipt&&ViewReceipts)||(x.Kind==WorkKind.Delivery&&ViewDeliveries)||(x.Kind==WorkKind.Rma&&ViewReturns)));
        modelBuilder.Entity<OmsRelease>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<InventoryBalance>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<StockMovement>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<AuditEvent>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<WorkOrderEvidence>().HasQueryFilter(x => x.WarehouseId == CurrentWarehouse);
        modelBuilder.Entity<WorkOrderEvidence>().HasIndex(x => new { x.WorkOrderId, x.Sha256 }).IsUnique();
        modelBuilder.Entity<WorkOrderEvidence>().HasOne<WorkOrder>().WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<AuditEvent>().HasOne<WorkOrder>().WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<WarehousePolicy>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<ReplenishmentRequest>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<OmsReleaseLine>().HasQueryFilter(x=>x.WorkOrder.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<OmsReleaseLine>().HasKey(x => new { x.ReleaseId, x.DemandLineId });
        modelBuilder.Entity<OmsRelease>().HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.ReleaseId);
        modelBuilder.Entity<OmsReleaseLine>().HasOne(x => x.WorkOrder).WithOne().HasForeignKey<OmsReleaseLine>(x => x.WorkOrderId);
        modelBuilder.Entity<ProcurementReceiptPlan>().HasQueryFilter(x=>x.WarehouseId==CurrentWarehouse);
        modelBuilder.Entity<ProcurementReceiptPlan>().HasIndex(x => new { x.LegalEntityId, x.WarehouseId, x.PurchaseOrderId }).IsUnique();
        modelBuilder.Entity<ProcurementPlanChange>().HasIndex(x => x.PlanId).IsUnique().HasFilter("\"Status\" = 'Prepared'");
        modelBuilder.Entity<ProcurementPlanChange>().HasOne<ProcurementReceiptPlan>().WithMany().HasForeignKey(x => x.PlanId);
        modelBuilder.Entity<WorkOrder>().HasIndex(x => new { x.ProcurementPlanId, x.ProcurementLineId });
        modelBuilder.Entity<WorkOrder>().HasIndex(x => x.ProcurementParentWorkOrderId).IsUnique();
        modelBuilder.Entity<WorkOrder>().HasOne<ProcurementReceiptPlan>().WithMany().HasForeignKey(x => x.ProcurementPlanId);
        modelBuilder.Entity<ProcurementQcOutbox>().HasKey(x => x.WorkOrderId);
        modelBuilder.Entity<ProcurementQcOutbox>().HasOne<WorkOrder>().WithOne().HasForeignKey<ProcurementQcOutbox>(x => x.WorkOrderId);
        modelBuilder.Entity<ProcurementQcOutbox>().HasIndex(x => new { x.Status, x.NextAttemptTicks });
    }
}
