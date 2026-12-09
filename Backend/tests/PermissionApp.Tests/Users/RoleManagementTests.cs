using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Me;
using PermissionApp.Application.Features.Roles;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Persistence;

namespace PermissionApp.Tests.Users;

public sealed class RoleManagementTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly RoleManagementService _service;
    private readonly User _superAdmin;
    private readonly User _merchantUser;
    private readonly Tenant _merchant;
    private readonly Role _merchantAdmin;
    private readonly Role _viewer;
    private readonly Role _bank;
    private readonly Role _superAdminRole;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> Grants(string area, params string[] actions) =>
        new Dictionary<string, IReadOnlyList<string>> { [area] = actions };

    public RoleManagementTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        _service = new RoleManagementService(
            new EfRoleRepository(_db),
            new EfRolePermissionRepository(_db),
            new EfPermissionRepository(_db),
            new EfUserRoleRepository(_db),
            new EfUserRepository(_db),
            new EfTransactionRunner(_db),
            new EfAuditLog(_db));

        _db.Permissions.AddRange(PermissionCatalogue.Areas.Select(a =>
            new Permission(a.Code, a.Name, a.Name, null, isSystemPermission: true, isActive: true)));

        _merchantAdmin = new Role(null, "Merchant Admin", DashboardRoles.Merchant, null, isSystemRole: true, isActive: true);
        _viewer = new Role(null, "Viewer", DashboardRoles.MerchantViewer, null, isSystemRole: true, isActive: true);
        _bank = new Role(null, "Bank", DashboardRoles.Bank, null, isSystemRole: true, isActive: true);
        _superAdminRole = new Role(null, "Super Admin", DashboardRoles.SuperAdmin, null, isSystemRole: true, isActive: true);
        _db.Roles.AddRange(_merchantAdmin, _viewer, _bank, _superAdminRole);

        _merchant = Tenant.CreateMerchant("Himal Traders", "MER001", "123456789", "9800000000", "owner@himal.test");
        _db.Tenants.Add(_merchant);

        _superAdmin = new User("root", "root@example.test", "hash", "Super", "Admin", null, UserType.SuperAdmin, null);
        _merchantUser = new User("himal", "himal@example.test", "hash", "Test", "User", "9800000001", UserType.Merchant, _merchant.Id);
        _db.Users.AddRange(_superAdmin, _merchantUser);
        _db.SaveChanges();
    }

    [Fact]
    public async Task The_super_admin_creates_a_role_with_chosen_permissions()
    {
        var role = await _service.CreateAsync(_superAdmin.Id, new SaveRoleRequest(" Cashier ", "Front desk",
            Grants(DashboardResources.Transactions, "read", "export")), Token);

        Assert.Equal("Cashier", role.Name);
        Assert.Equal("merchant", role.AppliesTo);
        Assert.Equal(["read", "export"], role.Permissions[DashboardResources.Transactions]);
        Assert.Equal(1, await _db.AuditLogs.CountAsync(a => a.Action == "role.created", Token));
    }

    [Fact]
    public async Task Ticking_an_action_also_grants_view()
    {
        var role = await _service.CreateAsync(_superAdmin.Id, new SaveRoleRequest("Locker", null,
            Grants(DashboardResources.Users, "lock")), Token);

        Assert.Equal(["read", "lock"], role.Permissions[DashboardResources.Users]);
    }

    [Fact]
    public async Task Merchant_roles_can_hold_merchants_for_onboarding_their_own_merchants()
    {
        var role = await _service.CreateAsync(_superAdmin.Id, new SaveRoleRequest("Distributor", null,
            Grants(DashboardResources.Merchants, "read", "create", "update")), Token);

        Assert.Equal(["read", "create", "update"], role.Permissions[DashboardResources.Merchants]);
    }

    [Fact]
    public async Task Custom_roles_can_hold_every_products_action()
    {
        var role = await _service.CreateAsync(_superAdmin.Id, new SaveRoleRequest("Main distributor", null,
            Grants(DashboardResources.Products, "read", "create", "update", "delete")), Token);

        Assert.Equal(["read", "create", "update", "delete"], role.Permissions[DashboardResources.Products]);
    }

    [Theory]
    [InlineData(DashboardResources.IssuingBanks)]
    [InlineData(DashboardResources.Roles)]
    public async Task Merchant_roles_cannot_hold_areas_that_show_other_organisations(string area)
    {
        var error = await Assert.ThrowsAsync<ConflictException>(() => _service.CreateAsync(_superAdmin.Id,
            new SaveRoleRequest("Too strong", null, Grants(area, "read")), Token));

        Assert.True(error.FieldErrors.ContainsKey("permissions"));
    }

    [Fact]
    public async Task Unknown_permissions_and_empty_roles_are_refused()
    {
        await Assert.ThrowsAsync<ConflictException>(() => _service.CreateAsync(_superAdmin.Id,
            new SaveRoleRequest("Odd", null, Grants(DashboardResources.Users, "fly")), Token));
        await Assert.ThrowsAsync<ConflictException>(() => _service.CreateAsync(_superAdmin.Id,
            new SaveRoleRequest("Empty", null, new Dictionary<string, IReadOnlyList<string>>()), Token));
    }

    [Fact]
    public async Task Role_names_must_be_unique()
    {
        var error = await Assert.ThrowsAsync<ConflictException>(() => _service.CreateAsync(_superAdmin.Id,
            new SaveRoleRequest("viewer", null, Grants(DashboardResources.Transactions, "read")), Token));

        Assert.True(error.FieldErrors.ContainsKey("name"));
    }

    [Fact]
    public async Task Only_the_super_admin_manages_roles()
    {
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.ListAsync(_merchantUser.Id, Token));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.CreateAsync(_merchantUser.Id,
            new SaveRoleRequest("Mine", null, Grants(DashboardResources.Transactions, "read")), Token));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.DeleteAsync(_merchantUser.Id, _viewer.Id, Token));
    }

    [Fact]
    public async Task Saving_replaces_the_roles_permissions()
    {
        var role = await _service.CreateAsync(_superAdmin.Id, new SaveRoleRequest("Cashier", null,
            new Dictionary<string, IReadOnlyList<string>>
            {
                [DashboardResources.Transactions] = ["read", "export"],
                [DashboardResources.Users] = ["read"]
            }), Token);

        var updated = await _service.UpdateAsync(_superAdmin.Id, role.Id, new SaveRoleRequest("Cashier", null,
            Grants(DashboardResources.Transactions, "read")), Token);

        Assert.Equal(["read"], updated.Permissions[DashboardResources.Transactions]);
        Assert.False(updated.Permissions.ContainsKey(DashboardResources.Users));
    }

    [Fact]
    public async Task Built_in_merchant_roles_can_be_edited()
    {
        var viewer = await _service.UpdateAsync(_superAdmin.Id, _viewer.Id, new SaveRoleRequest("Viewer", null,
            Grants(DashboardResources.Transactions, "read", "export")), Token);
        var admin = await _service.UpdateAsync(_superAdmin.Id, _merchantAdmin.Id, new SaveRoleRequest("Merchant Admin", null,
            Grants(DashboardResources.Users, "read", "create")), Token);

        Assert.Contains("export", viewer.Permissions[DashboardResources.Transactions]);
        Assert.Equal([DashboardResources.Users], admin.Permissions.Keys);
    }

    [Fact]
    public void Merchant_admin_starts_without_merchants_so_it_cant_create_merchants()
    {
        var grants = DashboardRoles.MerchantRoles.Single(r => r.Code == DashboardRoles.Merchant).Grants;

        Assert.DoesNotContain(DashboardResources.Merchants, grants.Keys);
        Assert.True(grants[DashboardResources.Users].HasFlag(PermissionAction.Create));
    }

    [Fact]
    public async Task Merchant_roles_can_be_given_categories()
    {
        var role = await _service.CreateAsync(_superAdmin.Id, new SaveRoleRequest("Catalogue keeper", null,
            Grants(DashboardResources.ProductCategories, "read", "create")), Token);

        Assert.Equal(["read", "create"], role.Permissions[DashboardResources.ProductCategories]);
    }

    [Fact]
    public async Task Built_in_roles_cannot_be_deleted()
    {
        await Assert.ThrowsAsync<ConflictException>(() => _service.DeleteAsync(_superAdmin.Id, _viewer.Id, Token));
    }

    [Fact]
    public async Task A_role_with_users_cannot_be_deleted_or_deactivated()
    {
        var role = await _service.CreateAsync(_superAdmin.Id, new SaveRoleRequest("Cashier", null,
            Grants(DashboardResources.Transactions, "read")), Token);
        _db.UserRoles.Add(new UserRole(_merchantUser.Id, _merchant.Id, role.Id));
        await _db.SaveChangesAsync(Token);

        await Assert.ThrowsAsync<ConflictException>(() => _service.DeleteAsync(_superAdmin.Id, role.Id, Token));
        await Assert.ThrowsAsync<ConflictException>(() => _service.SetActiveAsync(_superAdmin.Id, role.Id, active: false, Token));
    }

    [Fact]
    public async Task An_unused_custom_role_can_be_deleted()
    {
        var role = await _service.CreateAsync(_superAdmin.Id, new SaveRoleRequest("Cashier", null,
            Grants(DashboardResources.Transactions, "read")), Token);

        await _service.DeleteAsync(_superAdmin.Id, role.Id, Token);

        Assert.False(await _db.Roles.AnyAsync(r => r.Id == role.Id, Token));
        Assert.False(await _db.RolePermissions.AnyAsync(rp => rp.RoleId == role.Id, Token));
    }

    [Fact]
    public void Every_user_action_has_its_own_dashboard_permission()
    {
        var names = DashboardPermissions.FromGrants(new Dictionary<string, PermissionAction>
        {
            [DashboardResources.Users] = PermissionAction.Read | PermissionAction.ResetPassword
        });

        Assert.Contains(DashboardPermissions.UsersResetPassword, names);
        Assert.DoesNotContain(DashboardPermissions.UsersResetTwoFactor, names);
        Assert.DoesNotContain(DashboardPermissions.UsersLock, names);
    }

    [Fact]
    public async Task Deleting_merchant_admin_is_refused()
    {
        var error = await Assert.ThrowsAsync<ConflictException>(() => _service.DeleteAsync(_superAdmin.Id, _merchantAdmin.Id, Token));

        Assert.True(error.FieldErrors.ContainsKey("root"));
        Assert.True(await _db.Roles.AnyAsync(r => r.Id == _merchantAdmin.Id, Token));
    }

    /// <summary>Seeding, onboarding and sign-in look these roles up by code: none may ever be deletable.</summary>
    [Fact]
    public void Every_seeded_role_code_is_built_in()
    {
        string[] seeded = [DashboardRoles.SuperAdmin, DashboardRoles.Bank, .. DashboardRoles.MerchantRoles.Select(r => r.Code)];

        Assert.All(seeded, code => Assert.True(DashboardRoles.IsBuiltIn(code), $"{code} must be built in"));
        Assert.False(DashboardRoles.IsBuiltIn("custom-123"));
    }

    [Fact]
    public async Task Super_admin_can_edit_the_bank_and_super_admin_roles()
    {
        var bank = await _service.UpdateAsync(_superAdmin.Id, _bank.Id, new SaveRoleRequest("Bank", null,
            Grants(DashboardResources.Transactions, "read")), Token);
        var root = await _service.UpdateAsync(_superAdmin.Id, _superAdminRole.Id, new SaveRoleRequest("Super Admin", null,
            Grants(DashboardResources.Roles, "read", "update")), Token);

        Assert.Equal(["read"], bank.Permissions[DashboardResources.Transactions]);
        Assert.Equal(["read", "update"], root.Permissions[DashboardResources.Roles]);
    }

    [Fact]
    public async Task The_bank_role_still_cannot_hold_areas_that_show_other_organisations()
    {
        await Assert.ThrowsAsync<ConflictException>(() => _service.UpdateAsync(_superAdmin.Id, _bank.Id,
            new SaveRoleRequest("Bank", null, Grants(DashboardResources.IssuingBanks, "read")), Token));
    }

    /// <summary>Bank endpoints only serve a bank's own transactions and users, read-only for users.</summary>
    [Theory]
    [InlineData(DashboardResources.Lending, "read")]
    [InlineData(DashboardResources.Products, "read")]
    [InlineData(DashboardResources.ProductCategories, "update")]
    [InlineData(DashboardResources.Merchants, "read")]
    [InlineData(DashboardResources.Users, "create")]
    public async Task The_bank_role_cannot_hold_what_bank_users_cannot_use(string area, string action)
    {
        var error = await Assert.ThrowsAsync<ConflictException>(() => _service.UpdateAsync(_superAdmin.Id, _bank.Id,
            new SaveRoleRequest("Bank", null, Grants(area, action)), Token));

        Assert.True(error.FieldErrors.ContainsKey("permissions"));
    }

    /// <summary>What a new Bank role is seeded with must be something the Roles page lets it keep.</summary>
    [Fact]
    public void The_seeded_bank_grants_fit_what_the_bank_role_may_hold()
    {
        foreach (var (code, mask) in DashboardRoles.OrganisationGrants)
        {
            var area = PermissionCatalogue.Areas.Single(a => a.Code == code);
            Assert.NotNull(area.BankActions);
            var seeded = area.Actions.Where(a => mask.Has(a.Action)).Select(a => a.Key);
            Assert.All(seeded, key => Assert.Contains(key, area.BankActions!));
        }
    }

    [Fact]
    public async Task The_bank_role_can_hold_its_transactions_and_seeing_its_users()
    {
        var bank = await _service.UpdateAsync(_superAdmin.Id, _bank.Id, new SaveRoleRequest("Bank", null,
            new Dictionary<string, IReadOnlyList<string>>
            {
                [DashboardResources.Transactions] = ["read", "export"],
                [DashboardResources.Users] = ["read"]
            }), Token);

        Assert.Equal(["read", "export"], bank.Permissions[DashboardResources.Transactions]);
        Assert.Equal(["read"], bank.Permissions[DashboardResources.Users]);
    }

    [Fact]
    public async Task Super_admin_can_deactivate_and_reactivate_an_unused_bank_role()
    {
        var off = await _service.SetActiveAsync(_superAdmin.Id, _bank.Id, active: false, Token);
        var on = await _service.SetActiveAsync(_superAdmin.Id, _bank.Id, active: true, Token);

        Assert.False(off.IsActive);
        Assert.True(on.IsActive);
    }

    [Fact]
    public async Task Non_super_admins_cannot_edit_any_role()
    {
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.UpdateAsync(_merchantUser.Id, _merchantAdmin.Id,
            new SaveRoleRequest("Merchant Admin", null, Grants(DashboardResources.Users, "read")), Token));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.SetActiveAsync(_merchantUser.Id, _viewer.Id, false, Token));
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    /// <summary>Roles only set permissions; where a user works is chosen per user (User Management).</summary>
    [Fact]
    public async Task Roles_say_nothing_about_branches_or_outlets()
    {
        var role = await _service.CreateAsync(_superAdmin.Id, new SaveRoleRequest("Counter", null,
            Grants(DashboardResources.Lending, "read")), Token);

        Assert.DoesNotContain(typeof(ManagedRoleResponse).GetProperties(), p => p.Name == "Level");
        Assert.DoesNotContain(typeof(SaveRoleRequest).GetProperties(), p => p.Name == "Level");
        Assert.Equal("Counter", role.Name);
    }
}
