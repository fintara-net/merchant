using PermissionApp.Infrastructure.Rewards;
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
    public DbSet<RewardIntegration> RewardIntegrations => Set<RewardIntegration>();
    public DbSet<RewardProduct> RewardProducts => Set<RewardProduct>();
    public DbSet<RewardIssuance> RewardIssuances => Set<RewardIssuance>();
    public DbSet<StoredRewardSecret> StoredRewardSecrets => Set<StoredRewardSecret>();
    public DbSet<MerchantShareholder> MerchantShareholders => Set<MerchantShareholder>();
    public DbSet<MerchantContact> MerchantContacts => Set<MerchantContact>();
    public DbSet<MerchantDocument> MerchantDocuments => Set<MerchantDocument>();
    public DbSet<Terminal> Terminals => Set<Terminal>();
    public DbSet<SettlementAccount> SettlementAccounts => Set<SettlementAccount>();


    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}