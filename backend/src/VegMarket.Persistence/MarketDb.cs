using Microsoft.EntityFrameworkCore;
using VegMarket.Domain;

namespace VegMarket.Persistence;

public sealed class MarketDb(DbContextOptions<MarketDb> options) : DbContext(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<User> Users => Set<User>();
    public DbSet<BranchMembership> UserBranches => Set<BranchMembership>();
    public DbSet<Session> RefreshTokens => Set<Session>();
    public DbSet<AuditEntry> AuditLogs => Set<AuditEntry>();
    public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Party> Parties => Set<Party>();
    public DbSet<DocumentCounter> DocumentCounters => Set<DocumentCounter>();
    public DbSet<Purchase> Purchases => Set<Purchase>();
    public DbSet<PurchaseLine> PurchaseLines => Set<PurchaseLine>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<SaleLine> SaleLines => Set<SaleLine>();
    public DbSet<StockBalance> StockBalances => Set<StockBalance>();
    public DbSet<StockLayer> StockLayers => Set<StockLayer>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<TradeReturn> Returns => Set<TradeReturn>();
    public DbSet<TradeReturnLine> ReturnLines => Set<TradeReturnLine>();
    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();
    public DbSet<BranchProduct> BranchProducts => Set<BranchProduct>();
    public DbSet<Settlement> Settlements => Set<Settlement>();
    public DbSet<SettlementAllocation> SettlementAllocations => Set<SettlementAllocation>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<DailyClosing> DailyClosings => Set<DailyClosing>();
    public DbSet<StockTransfer> StockTransfers => Set<StockTransfer>();
    public DbSet<StockTransferLine> StockTransferLines => Set<StockTransferLine>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        var organizations = model.Entity<Organization>();
        organizations.Property(x => x.Slug).HasMaxLength(48);
        organizations.Property(x => x.Name).HasMaxLength(100);
        organizations.Property(x => x.TimeZone).HasMaxLength(64);
        organizations.HasIndex(x => x.Slug).IsUnique();

        var branches = model.Entity<Branch>();
        branches.Property(x => x.Code).HasMaxLength(24);
        branches.Property(x => x.Name).HasMaxLength(100);
        branches.Property(x => x.Address).HasMaxLength(300);
        branches.HasAlternateKey(x => new { x.OrganizationId, x.Id });
        branches.HasIndex(x => new { x.OrganizationId, x.Code }).IsUnique();
        branches.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        branches.HasOne<User>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.CreatedBy })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var users = model.Entity<User>();
        users.Property(x => x.Login).HasMaxLength(64);
        users.Property(x => x.Name).HasMaxLength(100);
        users.Property(x => x.Role).HasConversion<string>().HasMaxLength(16);
        users.HasAlternateKey(x => new { x.OrganizationId, x.Id });
        users.HasIndex(x => new { x.OrganizationId, x.Login }).IsUnique();
        users.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);

        var grants = model.Entity<BranchMembership>();
        grants.HasKey(x => new { x.OrganizationId, x.UserId, x.BranchId });
        grants.HasOne<User>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.UserId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        grants.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.BranchId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var sessions = model.Entity<Session>();
        sessions.Property(x => x.RefreshHash).HasMaxLength(64);
        sessions.HasIndex(x => x.RefreshHash).IsUnique();
        sessions.HasIndex(x => x.ExpiresAt);
        sessions.HasOne<User>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.UserId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var audits = model.Entity<AuditEntry>();
        audits.Property(x => x.Action).HasMaxLength(80);
        audits.HasIndex(x => new { x.OrganizationId, x.CreatedAt, x.Id });
        audits.HasOne<User>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.ActorId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var categories = model.Entity<ProductCategory>();
        categories.Property(x => x.Name).HasMaxLength(80);
        categories.Property(x => x.NormalizedName).HasMaxLength(80);
        categories.HasAlternateKey(x => new { x.OrganizationId, x.Id });
        categories.HasIndex(x => new { x.OrganizationId, x.NormalizedName }).IsUnique();
        categories.HasOne<User>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.CreatedBy })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var products = model.Entity<Product>();
        products.Property(x => x.Code).HasMaxLength(32).UseCollation("C");
        products.Property(x => x.Name).HasMaxLength(100);
        products.Property(x => x.Unit).HasConversion<string>().HasMaxLength(16);
        products.HasAlternateKey(x => new { x.OrganizationId, x.Id });
        products.HasIndex(x => new { x.OrganizationId, x.Code }).IsUnique();
        products.HasOne<ProductCategory>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.CategoryId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        products.HasOne<User>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.CreatedBy })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        products.Property(x => x.RetailPrice).HasPrecision(12, 2);
        products.Property(x => x.WholesalePrice).HasPrecision(12, 2);
        products.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Products_RetailPrice", "\"RetailPrice\" IS NULL OR \"RetailPrice\" >= 0");
            t.HasCheckConstraint("CK_Products_WholesalePrice", "\"WholesalePrice\" IS NULL OR \"WholesalePrice\" >= 0");
        });

        OnTradeCreating(model);
        OnReturnsAndStockCreating(model);
        OnSettlementsCreating(model);
        OnOperationsCreating(model);
        OnTransfersCreating(model);
    }

    private static void OnTransfersCreating(ModelBuilder model)
    {
        var transfers = model.Entity<StockTransfer>();
        transfers.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        transfers.HasAlternateKey(x => new { x.OrganizationId, x.Id });
        transfers.HasIndex(x => new { x.OrganizationId, x.ClientRequestId }).IsUnique();
        transfers.HasIndex(x => new { x.OrganizationId, x.FromBranchId, x.Number }).IsUnique();
        transfers.HasIndex(x => new { x.OrganizationId, x.ToBranchId, x.Id });
        transfers.HasIndex(x => new { x.OrganizationId, x.FromBranchId, x.Id });
        transfers.Property(x => x.Note).HasMaxLength(300);
        transfers.Property(x => x.ReceiptNote).HasMaxLength(300);
        transfers.ToTable(t => t.HasCheckConstraint("CK_StockTransfers_Branches", "\"FromBranchId\" <> \"ToBranchId\""));
        transfers.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.FromBranchId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        transfers.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.ToBranchId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        transfers.HasOne<User>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.RequestedBy })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        transfers.HasMany(x => x.Lines).WithOne().HasForeignKey(x => new { x.OrganizationId, x.TransferId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var lines = model.Entity<StockTransferLine>();
        lines.HasIndex(x => new { x.OrganizationId, x.TransferId, x.LineNumber }).IsUnique();
        Quantity(lines.Property(x => x.Requested));
        lines.Property(x => x.Dispatched).HasPrecision(12, 3);
        lines.Property(x => x.Received).HasPrecision(12, 3);
        Money(lines.Property(x => x.Cost), 16);
        Money(lines.Property(x => x.ReceivedValue), 16);
        lines.ToTable(t => t.HasCheckConstraint("CK_StockTransferLines_Quantities",
            "\"Requested\" > 0 AND (\"Dispatched\" IS NULL OR \"Dispatched\" >= 0) " +
            "AND (\"Received\" IS NULL OR (\"Received\" >= 0 AND \"Received\" <= \"Dispatched\")) " +
            "AND \"Cost\" >= 0 AND \"ReceivedValue\" >= 0 AND \"ReceivedValue\" <= \"Cost\""));
        lines.HasOne<Product>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.ProductId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    private static void OnOperationsCreating(ModelBuilder model)
    {
        var expenses = model.Entity<Expense>();
        expenses.HasAlternateKey(x => new { x.OrganizationId, x.Id });
        expenses.HasIndex(x => new { x.OrganizationId, x.ClientRequestId }).IsUnique();
        expenses.HasIndex(x => new { x.OrganizationId, x.BranchId, x.Number }).IsUnique();
        expenses.HasIndex(x => new { x.OrganizationId, x.BranchId, x.BusinessDate });
        expenses.Property(x => x.Category).HasMaxLength(60);
        expenses.Property(x => x.Mode).HasConversion<string>().HasMaxLength(16);
        Money(expenses.Property(x => x.Amount));
        expenses.Property(x => x.Note).HasMaxLength(300);
        expenses.ToTable(t => t.HasCheckConstraint("CK_Expenses_Amount", "\"Amount\" > 0"));
        expenses.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.BranchId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        expenses.HasOne<User>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.CreatedBy })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var closings = model.Entity<DailyClosing>();
        closings.HasIndex(x => new { x.OrganizationId, x.BranchId, x.BusinessDate }).IsUnique();
        foreach (var property in new[] { nameof(DailyClosing.OpeningCash), nameof(DailyClosing.CashSales),
            nameof(DailyClosing.CashCollections), nameof(DailyClosing.CashPurchaseRefunds), nameof(DailyClosing.CashSaleRefunds),
            nameof(DailyClosing.CashPurchases), nameof(DailyClosing.CashSupplierPayments), nameof(DailyClosing.CashExpenses),
            nameof(DailyClosing.ExpectedCash), nameof(DailyClosing.CountedCash), nameof(DailyClosing.Difference),
            nameof(DailyClosing.TakenOut) })
            closings.Property<decimal>(property).HasPrecision(16, 2);
        closings.Property(x => x.Note).HasMaxLength(300);
        closings.ToTable(t => t.HasCheckConstraint("CK_DailyClosings_Cash",
            "\"CountedCash\" >= 0 AND \"TakenOut\" >= 0 AND \"TakenOut\" <= \"CountedCash\" " +
            "AND \"Difference\" = \"CountedCash\" - \"ExpectedCash\""));
        closings.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.BranchId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        closings.HasOne<User>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.ClosedBy })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    private static void OnSettlementsCreating(ModelBuilder model)
    {
        var settlements = model.Entity<Settlement>();
        settlements.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        settlements.HasAlternateKey(x => new { x.OrganizationId, x.Id });
        settlements.HasIndex(x => new { x.OrganizationId, x.ClientRequestId }).IsUnique();
        settlements.HasIndex(x => new { x.OrganizationId, x.BranchId, x.Kind, x.Number }).IsUnique();
        settlements.HasIndex(x => new { x.OrganizationId, x.BranchId, x.BusinessDate });
        settlements.HasIndex(x => new { x.OrganizationId, x.PartyId });
        Money(settlements.Property(x => x.Amount));
        settlements.Property(x => x.Note).HasMaxLength(300);
        settlements.ToTable(t => t.HasCheckConstraint("CK_Settlements_Amount", "\"Amount\" > 0"));
        settlements.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.BranchId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        settlements.HasOne<Party>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.PartyId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        settlements.HasOne<User>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.CreatedBy })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        settlements.HasMany(x => x.Allocations).WithOne().HasForeignKey(x => new { x.OrganizationId, x.SettlementId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        settlements.HasMany(x => x.Payments).WithOne().HasForeignKey(x => x.SettlementId).OnDelete(DeleteBehavior.Restrict);

        var payments = model.Entity<SettlementPayment>();
        payments.HasKey(x => new { x.SettlementId, x.Mode });
        payments.Property(x => x.Mode).HasConversion<string>().HasMaxLength(16);
        Money(payments.Property(x => x.Amount));
        payments.ToTable("SettlementPayments", t => t.HasCheckConstraint("CK_SettlementPayments_Amount", "\"Amount\" > 0"));

        var allocations = model.Entity<SettlementAllocation>();
        allocations.HasIndex(x => new { x.OrganizationId, x.SaleId });
        allocations.HasIndex(x => new { x.OrganizationId, x.PurchaseId });
        Money(allocations.Property(x => x.Amount));
        allocations.ToTable("SettlementAllocations", t =>
        {
            t.HasCheckConstraint("CK_SettlementAllocations_Amount", "\"Amount\" > 0");
            t.HasCheckConstraint("CK_SettlementAllocations_Bill",
                "(\"SaleId\" IS NOT NULL AND \"PurchaseId\" IS NULL) OR (\"PurchaseId\" IS NOT NULL AND \"SaleId\" IS NULL)");
        });
        allocations.HasOne<Sale>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.SaleId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        allocations.HasOne<Purchase>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.PurchaseId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    private static void OnReturnsAndStockCreating(ModelBuilder model)
    {
        var returns = model.Entity<TradeReturn>();
        returns.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        returns.HasAlternateKey(x => new { x.OrganizationId, x.Id });
        returns.HasIndex(x => new { x.OrganizationId, x.ClientRequestId }).IsUnique();
        returns.HasIndex(x => new { x.OrganizationId, x.BranchId, x.Kind, x.Number }).IsUnique();
        returns.HasIndex(x => new { x.OrganizationId, x.BranchId, x.BusinessDate });
        returns.HasIndex(x => new { x.OrganizationId, x.SaleId });
        returns.HasIndex(x => new { x.OrganizationId, x.PurchaseId });
        returns.HasIndex(x => new { x.OrganizationId, x.PartyId });
        Money(returns.Property(x => x.Total));
        Money(returns.Property(x => x.Refunded));
        Money(returns.Property(x => x.Credit));
        Money(returns.Property(x => x.Cost));
        returns.Property(x => x.Note).HasMaxLength(300);
        returns.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Returns_Amounts",
                "\"Total\" >= 0 AND \"Refunded\" >= 0 AND \"Credit\" >= 0 AND \"Cost\" >= 0 AND \"Total\" = \"Refunded\" + \"Credit\"");
            t.HasCheckConstraint("CK_Returns_Source",
                "(\"Kind\" = 'SaleReturn' AND \"SaleId\" IS NOT NULL AND \"PurchaseId\" IS NULL) OR " +
                "(\"Kind\" = 'PurchaseReturn' AND \"PurchaseId\" IS NOT NULL AND \"SaleId\" IS NULL)");
        });
        returns.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.BranchId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        returns.HasOne<Sale>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.SaleId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        returns.HasOne<Purchase>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.PurchaseId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        returns.HasOne<Party>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.PartyId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        returns.HasOne<User>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.CreatedBy })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        returns.HasMany(x => x.Lines).WithOne().HasForeignKey(x => new { x.OrganizationId, x.ReturnId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        returns.HasMany(x => x.Payments).WithOne().HasForeignKey(x => x.ReturnId).OnDelete(DeleteBehavior.Restrict);

        var returnLines = model.Entity<TradeReturnLine>();
        returnLines.HasIndex(x => new { x.OrganizationId, x.ReturnId, x.LineNumber }).IsUnique();
        returnLines.HasIndex(x => new { x.OrganizationId, x.SourceLineId });
        Quantity(returnLines.Property(x => x.Quantity));
        Rate(returnLines.Property(x => x.Rate));
        Money(returnLines.Property(x => x.Amount));
        Money(returnLines.Property(x => x.Cost));
        returnLines.ToTable(t => t.HasCheckConstraint("CK_ReturnLines_Amounts",
            "\"Quantity\" > 0 AND \"Rate\" >= 0 AND \"Amount\" >= 0 AND \"Cost\" >= 0"));
        returnLines.HasOne<Product>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.ProductId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var returnPayments = model.Entity<TradeReturnPayment>();
        returnPayments.HasKey(x => new { x.ReturnId, x.Mode });
        returnPayments.Property(x => x.Mode).HasConversion<string>().HasMaxLength(16);
        Money(returnPayments.Property(x => x.Amount));
        returnPayments.ToTable("ReturnPayments", t => t.HasCheckConstraint("CK_ReturnPayments_Amount", "\"Amount\" > 0"));

        var adjustments = model.Entity<StockAdjustment>();
        adjustments.Property(x => x.Reason).HasConversion<string>().HasMaxLength(16);
        adjustments.HasAlternateKey(x => new { x.OrganizationId, x.Id });
        adjustments.HasIndex(x => new { x.OrganizationId, x.ClientRequestId }).IsUnique();
        adjustments.HasIndex(x => new { x.OrganizationId, x.BranchId, x.Number }).IsUnique();
        Money(adjustments.Property(x => x.Value), 16);
        adjustments.Property(x => x.Note).HasMaxLength(300);
        adjustments.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.BranchId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        adjustments.HasOne<User>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.CreatedBy })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        adjustments.HasMany(x => x.Lines).WithOne().HasForeignKey(x => new { x.OrganizationId, x.AdjustmentId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var adjustmentLines = model.Entity<StockAdjustmentLine>();
        adjustmentLines.HasIndex(x => new { x.OrganizationId, x.AdjustmentId, x.LineNumber }).IsUnique();
        Quantity(adjustmentLines.Property(x => x.SystemQuantity), 14);
        Quantity(adjustmentLines.Property(x => x.CountedQuantity));
        Quantity(adjustmentLines.Property(x => x.Difference), 14);
        Money(adjustmentLines.Property(x => x.Value), 16);
        adjustmentLines.ToTable("StockAdjustmentLines", t => t.HasCheckConstraint("CK_StockAdjustmentLines_Counted",
            "\"CountedQuantity\" >= 0 AND \"Difference\" = \"CountedQuantity\" - \"SystemQuantity\""));
        adjustmentLines.HasOne<Product>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.ProductId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var branchProducts = model.Entity<BranchProduct>();
        branchProducts.HasKey(x => new { x.OrganizationId, x.BranchId, x.ProductId });
        branchProducts.Property(x => x.RetailPrice).HasPrecision(12, 2);
        branchProducts.Property(x => x.WholesalePrice).HasPrecision(12, 2);
        branchProducts.Property(x => x.MinimumStock).HasPrecision(12, 3);
        branchProducts.ToTable(t => t.HasCheckConstraint("CK_BranchProducts_Values",
            "(\"RetailPrice\" IS NULL OR \"RetailPrice\" >= 0) AND (\"WholesalePrice\" IS NULL OR \"WholesalePrice\" >= 0) " +
            "AND (\"MinimumStock\" IS NULL OR \"MinimumStock\" > 0)"));
        branchProducts.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.BranchId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        branchProducts.HasOne<Product>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.ProductId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        branchProducts.HasOne<User>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.UpdatedBy })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    private static void OnTradeCreating(ModelBuilder model)
    {
        var parties = model.Entity<Party>();
        parties.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        parties.Property(x => x.Name).HasMaxLength(100);
        parties.Property(x => x.Phone).HasMaxLength(20);
        parties.Property(x => x.Address).HasMaxLength(300);
        parties.HasAlternateKey(x => new { x.OrganizationId, x.Id });
        parties.HasIndex(x => new { x.OrganizationId, x.Kind, x.Name });
        parties.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        parties.HasOne<User>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.CreatedBy })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var counters = model.Entity<DocumentCounter>();
        counters.HasKey(x => new { x.OrganizationId, x.BranchId, x.Kind });
        counters.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        counters.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.BranchId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var purchases = model.Entity<Purchase>();
        purchases.HasAlternateKey(x => new { x.OrganizationId, x.Id });
        purchases.HasIndex(x => new { x.OrganizationId, x.ClientRequestId }).IsUnique();
        purchases.HasIndex(x => new { x.OrganizationId, x.BranchId, x.Number }).IsUnique();
        purchases.HasIndex(x => new { x.OrganizationId, x.BranchId, x.BusinessDate });
        purchases.HasIndex(x => new { x.OrganizationId, x.SupplierId });
        Money(purchases.Property(x => x.Total));
        Money(purchases.Property(x => x.Paid));
        Money(purchases.Property(x => x.Balance));
        Money(purchases.Property(x => x.TransportCharges));
        purchases.Property(x => x.Note).HasMaxLength(300);
        purchases.ToTable(t => t.HasCheckConstraint("CK_Purchases_Amounts",
            "\"Total\" >= 0 AND \"Paid\" >= 0 AND \"TransportCharges\" >= 0 AND \"Balance\" = \"Total\" - \"Paid\" AND \"Balance\" >= 0"));
        purchases.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.BranchId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        purchases.HasOne<Party>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.SupplierId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        purchases.HasOne<User>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.CreatedBy })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        purchases.HasMany(x => x.Lines).WithOne().HasForeignKey(x => new { x.OrganizationId, x.PurchaseId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        purchases.HasMany(x => x.Payments).WithOne().HasForeignKey(x => x.PurchaseId).OnDelete(DeleteBehavior.Restrict);

        var purchaseLines = model.Entity<PurchaseLine>();
        purchaseLines.HasAlternateKey(x => new { x.OrganizationId, x.Id });
        purchaseLines.HasIndex(x => new { x.OrganizationId, x.PurchaseId, x.LineNumber }).IsUnique();
        Quantity(purchaseLines.Property(x => x.Quantity));
        Rate(purchaseLines.Property(x => x.Rate));
        Money(purchaseLines.Property(x => x.Discount));
        Money(purchaseLines.Property(x => x.Amount));
        purchaseLines.ToTable(t => t.HasCheckConstraint("CK_PurchaseLines_Amounts",
            "\"Quantity\" > 0 AND \"Rate\" >= 0 AND \"Discount\" >= 0 AND \"Amount\" >= 0"));
        purchaseLines.HasOne<Product>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.ProductId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var purchasePayments = model.Entity<PurchasePayment>();
        purchasePayments.HasKey(x => new { x.PurchaseId, x.Mode });
        purchasePayments.Property(x => x.Mode).HasConversion<string>().HasMaxLength(16);
        Money(purchasePayments.Property(x => x.Amount));
        purchasePayments.ToTable(t => t.HasCheckConstraint("CK_PurchasePayments_Amount", "\"Amount\" > 0"));

        var sales = model.Entity<Sale>();
        sales.HasAlternateKey(x => new { x.OrganizationId, x.Id });
        sales.HasIndex(x => new { x.OrganizationId, x.ClientRequestId }).IsUnique();
        sales.HasIndex(x => new { x.OrganizationId, x.BranchId, x.Number }).IsUnique();
        sales.HasIndex(x => new { x.OrganizationId, x.BranchId, x.BusinessDate });
        sales.HasIndex(x => new { x.OrganizationId, x.CustomerId });
        Money(sales.Property(x => x.Total));
        Money(sales.Property(x => x.Paid));
        Money(sales.Property(x => x.Balance));
        Money(sales.Property(x => x.CostOfGoods));
        sales.Property(x => x.Note).HasMaxLength(300);
        sales.ToTable(t => t.HasCheckConstraint("CK_Sales_Amounts",
            "\"Total\" >= 0 AND \"Paid\" >= 0 AND \"CostOfGoods\" >= 0 AND \"Balance\" = \"Total\" - \"Paid\" AND \"Balance\" >= 0"));
        sales.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.BranchId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        sales.HasOne<Party>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.CustomerId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        sales.HasOne<User>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.CreatedBy })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        sales.HasMany(x => x.Lines).WithOne().HasForeignKey(x => new { x.OrganizationId, x.SaleId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        sales.HasMany(x => x.Payments).WithOne().HasForeignKey(x => x.SaleId).OnDelete(DeleteBehavior.Restrict);

        var saleLines = model.Entity<SaleLine>();
        saleLines.HasIndex(x => new { x.OrganizationId, x.SaleId, x.LineNumber }).IsUnique();
        Quantity(saleLines.Property(x => x.Quantity));
        Rate(saleLines.Property(x => x.Rate));
        Money(saleLines.Property(x => x.Discount));
        Money(saleLines.Property(x => x.Amount));
        Money(saleLines.Property(x => x.Cost));
        saleLines.ToTable(t => t.HasCheckConstraint("CK_SaleLines_Amounts",
            "\"Quantity\" > 0 AND \"Rate\" >= 0 AND \"Discount\" >= 0 AND \"Amount\" >= 0 AND \"Cost\" >= 0"));
        saleLines.HasOne<Product>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.ProductId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var salePayments = model.Entity<SalePayment>();
        salePayments.HasKey(x => new { x.SaleId, x.Mode });
        salePayments.Property(x => x.Mode).HasConversion<string>().HasMaxLength(16);
        Money(salePayments.Property(x => x.Amount));
        salePayments.ToTable(t => t.HasCheckConstraint("CK_SalePayments_Amount", "\"Amount\" > 0"));

        var balances = model.Entity<StockBalance>();
        balances.HasKey(x => new { x.OrganizationId, x.BranchId, x.ProductId });
        Quantity(balances.Property(x => x.Quantity), 14);
        Money(balances.Property(x => x.Value), 16);
        balances.ToTable(t => t.HasCheckConstraint("CK_StockBalances_NotNegative", "\"Quantity\" >= 0 AND \"Value\" >= 0"));
        balances.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.BranchId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        balances.HasOne<Product>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.ProductId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var layers = model.Entity<StockLayer>();
        Quantity(layers.Property(x => x.Quantity));
        Quantity(layers.Property(x => x.RemainingQuantity));
        Money(layers.Property(x => x.RemainingValue), 16);
        layers.HasIndex(x => new { x.OrganizationId, x.BranchId, x.ProductId, x.CreatedAt, x.Id })
            .HasFilter("\"RemainingQuantity\" > 0");
        layers.HasIndex(x => new { x.OrganizationId, x.SourceLineId }).IsUnique();
        layers.ToTable(t => t.HasCheckConstraint("CK_StockLayers_Remaining",
            "\"RemainingQuantity\" >= 0 AND \"RemainingQuantity\" <= \"Quantity\" AND \"RemainingValue\" >= 0"));
        layers.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.BranchId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        layers.HasOne<Product>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.ProductId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var movements = model.Entity<StockMovement>();
        movements.Property(x => x.Id).UseIdentityAlwaysColumn();
        movements.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        Quantity(movements.Property(x => x.Quantity), 14);
        Money(movements.Property(x => x.Value), 16);
        Quantity(movements.Property(x => x.QuantityAfter), 14);
        movements.HasIndex(x => new { x.OrganizationId, x.BranchId, x.ProductId, x.Id });
        movements.HasIndex(x => new { x.OrganizationId, x.DocumentId });
        movements.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.BranchId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        movements.HasOne<Product>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.ProductId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        movements.HasOne<User>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.CreatedBy })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    private static void Money(Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<decimal> property,
        int precision = 14) => property.HasPrecision(precision, 2);

    private static void Rate(Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<decimal> property) =>
        property.HasPrecision(12, 2);

    private static void Quantity(Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<decimal> property,
        int precision = 12) => property.HasPrecision(precision, 3);
}
