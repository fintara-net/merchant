using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Me;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Persistence;

namespace PermissionApp.Tests.Users;

public sealed class MerchantRoleTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly DashboardUserService _service;
    private readonly User _superAdmin;
    private readonly User _merchantUser;
    private readonly User _bankUser;
    private readonly Tenant _merchant;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public MerchantRoleTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var roles = new EfRoleRepository(_db);
        var userRoles = new EfUserRoleRepository(_db);
        _service = new DashboardUserService(
            new EfUserRepository(_db),
            new EfTenantRepository(_db),
            new EfUserTenantRepository(_db),
            userRoles,
            roles,
            new EfRefreshTokenRepository(_db),
            new EfRecoveryCodeRepository(_db),
            new SuperAdminGuard(roles, userRoles),
            new PasswordHasher<User>(),
            new EfTransactionRunner(_db),
            new EfAuditLog(_db),
            TimeProvider.System);

        foreach (var definition in DashboardRoles.MerchantRoles)
        {
            _db.Roles.Add(new Role(null, definition.Name, definition.Code, definition.Description, isSystemRole: true, isActive: true));
        }

        _merchant = Tenant.CreateMerchant("Himal Traders", "MER001", "123456789", "9800000000", "owner@himal.test");
        var bank = Tenant.CreateBank("Test Bank", "TESTNPKA");
        _db.Tenants.AddRange(_merchant, bank);

        _superAdmin = NewUser("root", UserType.SuperAdmin, null);
        _merchantUser = NewUser("himal", UserType.Merchant, _merchant.Id);
        _bankUser = NewUser("teller", UserType.Bank, bank.Id);
        _db.Users.AddRange(_superAdmin, _merchantUser, _bankUser);
        _db.SaveChanges();

        var admin = _db.Roles.Single(r => r.Code == DashboardRoles.Merchant);
        _db.UserRoles.Add(new UserRole(_merchantUser.Id, _merchant.Id, admin.Id));
        _db.SaveChanges();
    }

    private static User NewUser(string username, UserType type, Guid? organisationId) =>
        new(username, $"{username}@example.test", "hash", "Test", "User", "9800000001", type, organisationId);

    private List<string> RoleCodesOf(Guid userId) =>
        (from userRole in _db.UserRoles
         join role in _db.Roles on userRole.RoleId equals role.Id
         where userRole.UserId == userId
         select role.Code).ToList();

    [Fact]
    public async Task Changing_a_role_replaces_the_old_one_and_is_audited()
    {
        var response = await _service.ChangeRoleAsync(
            _superAdmin.Id, _merchantUser.Id, new ChangeUserRoleRequest(DashboardRoles.MerchantViewer), Token);

        Assert.Equal(DashboardRoles.MerchantViewer, response.RoleCode);
        Assert.Equal("Viewer", response.RoleName);
        Assert.Equal([DashboardRoles.MerchantViewer], RoleCodesOf(_merchantUser.Id));
        Assert.Equal(1, await _db.AuditLogs.CountAsync(a => a.Action == "user.role_changed", Token));
    }

    [Fact]
    public async Task Choosing_the_current_role_changes_nothing()
    {
        await _service.ChangeRoleAsync(
            _superAdmin.Id, _merchantUser.Id, new ChangeUserRoleRequest(DashboardRoles.Merchant), Token);

        Assert.Equal([DashboardRoles.Merchant], RoleCodesOf(_merchantUser.Id));
        Assert.Equal(0, await _db.AuditLogs.CountAsync(a => a.Action == "user.role_changed", Token));
    }

    [Fact]
    public async Task Only_the_super_admin_can_change_a_role()
    {
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.ChangeRoleAsync(
            _merchantUser.Id, _merchantUser.Id, new ChangeUserRoleRequest(DashboardRoles.MerchantViewer), Token));

        Assert.Equal([DashboardRoles.Merchant], RoleCodesOf(_merchantUser.Id));
    }

    [Fact]
    public async Task Bank_users_cannot_be_given_a_merchant_role()
    {
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.ChangeRoleAsync(
            _superAdmin.Id, _bankUser.Id, new ChangeUserRoleRequest(DashboardRoles.MerchantViewer), Token));
    }

    [Theory]
    [InlineData(DashboardRoles.SuperAdmin)]
    [InlineData(DashboardRoles.Bank)]
    [InlineData("made-up")]
    public async Task Roles_outside_the_merchant_list_are_refused(string roleCode)
    {
        await Assert.ThrowsAsync<ConflictException>(() => _service.ChangeRoleAsync(
            _superAdmin.Id, _merchantUser.Id, new ChangeUserRoleRequest(roleCode), Token));

        Assert.Equal([DashboardRoles.Merchant], RoleCodesOf(_merchantUser.Id));
    }

    [Fact]
    public async Task The_users_list_shows_each_role()
    {
        var page = await _service.ListAsync(_superAdmin.Id, "merchant", null, 1, 10, Token);

        var user = Assert.Single(page.Items);
        Assert.Equal(DashboardRoles.Merchant, user.RoleCode);
        Assert.Equal("Merchant Admin", user.RoleName);
    }

    [Fact]
    public void Viewer_sees_transactions_only()
    {
        var viewer = DashboardRoles.MerchantRoles.Single(r => r.Code == DashboardRoles.MerchantViewer);

        Assert.Equal([DashboardPermissions.TransactionsRead], DashboardPermissions.FromGrants(viewer.Grants));
    }

    [Fact]
    public void Manager_exports_transactions_and_sees_users_but_cannot_change_them()
    {
        var manager = DashboardRoles.MerchantRoles.Single(r => r.Code == DashboardRoles.MerchantManager);

        Assert.Equal(
            [DashboardPermissions.TransactionsRead, DashboardPermissions.TransactionsExport, DashboardPermissions.UsersRead],
            DashboardPermissions.FromGrants(manager.Grants));
    }

    [Fact]
    public void Finer_user_permissions_follow_each_action()
    {
        var names = DashboardPermissions.FromGrants(new Dictionary<string, PermissionAction>
        {
            [DashboardResources.Users] = PermissionAction.Read | PermissionAction.Update
        });

        Assert.Contains(DashboardPermissions.UsersUpdate, names);
        Assert.DoesNotContain(DashboardPermissions.UsersCreate, names);
        Assert.DoesNotContain(DashboardPermissions.UsersDeactivate, names);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
