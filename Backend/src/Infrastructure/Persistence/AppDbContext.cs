using Microsoft.EntityFrameworkCore;
using PermissionApp.Domain.Entities;


namespace PermissionApp.Infrastructure.Persistence;

public sealed class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<UserBranch> UserBranches => Set<UserBranch>();
    public DbSet<UserTenant> UserTenants => Set<UserTenant>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<RecoveryCode> RecoveryCodes => Set<RecoveryCode>();
    public DbSet<LogLevelSetting> LogLevelSettings => Set<LogLevelSetting>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<MerchantShareholder> MerchantShareholders => Set<MerchantShareholder>();
    public DbSet<MerchantContact> MerchantContacts => Set<MerchantContact>();
    public DbSet<MerchantDocument> MerchantDocuments => Set<MerchantDocument>();
    public DbSet<MerchantUpload> MerchantUploads => Set<MerchantUpload>();
    public DbSet<Terminal> Terminals => Set<Terminal>();
    public DbSet<SettlementAccount> SettlementAccounts => Set<SettlementAccount>();
    public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Brand> Brands => Set<Brand>();
    public DbSet<LoanApplication> LoanApplications => Set<LoanApplication>();
    public DbSet<LoanInstalment> LoanInstalments => Set<LoanInstalment>();
    public DbSet<LoanNumberCounter> LoanNumberCounters => Set<LoanNumberCounter>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();


    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}