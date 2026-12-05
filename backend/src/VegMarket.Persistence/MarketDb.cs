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
    }
}
