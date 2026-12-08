using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Me;
using PermissionApp.Application.Features.Organisations;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.Infrastructure.Transactions;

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
        var rolePermissions = new EfRolePermissionRepository(_db);
        var permissions = new EfPermissionRepository(_db);
        _service = new DashboardUserService(
            new EfUserRepository(_db),
            new EfTenantRepository(_db),
            new EfUserTenantRepository(_db),
            userRoles,
            roles,
            new EfRefreshTokenRepository(_db),
            new EfRecoveryCodeRepository(_db),
            new SuperAdminGuard(roles, userRoles),
            new EffectivePermissionsResolver(userRoles, rolePermissions, permissions, roles, new EfUserRepository(_db)),
            rolePermissions,
            permissions,
            new PasswordHasher<User>(),
            new EfTransactionRunner(_db),
            new EfAuditLog(_db),
            TimeProvider.System,
            new MerchantScope(new EfTenantRepository(_db)));

        var catalogue = PermissionCatalogue.Areas
            .ToDictionary(a => a.Code, a => new Permission(a.Code, a.Name, a.Name, null, isSystemPermission: true, isActive: true));
        _db.Permissions.AddRange(catalogue.Values);
        foreach (var definition in DashboardRoles.MerchantRoles)
        {
            var role = new Role(null, definition.Name, definition.Code, definition.Description, isSystemRole: true, isActive: true);
            _db.Roles.Add(role);
            foreach (var (resource, actions) in definition.Grants)
            {
                _db.RolePermissions.Add(new RolePermission(role.Id, catalogue[resource].Id, actions));
            }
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
    public async Task A_merchant_admin_cannot_change_their_own_role()
    {
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.ChangeRoleAsync(
            _merchantUser.Id, _merchantUser.Id, new ChangeUserRoleRequest(DashboardRoles.MerchantViewer), Token));

        Assert.Equal([DashboardRoles.Merchant], RoleCodesOf(_merchantUser.Id));
    }

    private static CreateDashboardUserRequest NewMerchantUser(string username, Guid? merchantId, string? roleCode) =>
        new(username, "New", null, "Person", "9800000002", $"{username}@example.test", "active", "merchant", null, merchantId, roleCode);

    private User AddMerchantUser(string username, Guid merchantId, string roleCode)
    {
        var user = NewUser(username, UserType.Merchant, merchantId);
        _db.Users.Add(user);
        _db.SaveChanges();
        _db.UserRoles.Add(new UserRole(user.Id, merchantId, _db.Roles.Single(r => r.Code == roleCode).Id));
        _db.SaveChanges();
        return user;
    }

    private Tenant AddOtherMerchant()
    {
        var other = Tenant.CreateMerchant("Other Store", "MER002", "987654321", "9800000003", "owner@other.test");
        _db.Tenants.Add(other);
        _db.SaveChanges();
        return other;
    }

    [Fact]
    public async Task The_super_admin_can_add_a_user_to_any_merchant_with_a_role()
    {
        var created = await _service.CreateAsync(
            _superAdmin.Id, NewMerchantUser("newstaff", _merchant.Id, DashboardRoles.MerchantManager), Token);

        Assert.Equal(_merchant.Id, created.User.MerchantId);
        Assert.Equal(DashboardRoles.MerchantManager, created.User.RoleCode);
        Assert.NotEmpty(created.TemporaryPassword);
    }

    [Fact]
    public async Task A_merchant_admin_adds_users_to_their_own_merchant()
    {
        var created = await _service.CreateAsync(
            _merchantUser.Id, NewMerchantUser("cashier", null, DashboardRoles.MerchantViewer), Token);

        Assert.Equal(_merchant.Id, created.User.MerchantId);
        Assert.Equal(DashboardRoles.MerchantViewer, created.User.RoleCode);
    }

    [Fact]
    public async Task A_merchant_admin_cannot_add_users_to_another_merchant()
    {
        var other = AddOtherMerchant();

        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.CreateAsync(
            _merchantUser.Id, NewMerchantUser("intruder", other.Id, DashboardRoles.MerchantViewer), Token));
    }

    [Fact]
    public async Task A_merchant_admin_cannot_create_a_bank_user()
    {
        var request = new CreateDashboardUserRequest("banker", "New", null, "Person", "9800000002",
            "banker@example.test", "active", "bank", _bankUser.OrganisationId);

        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.CreateAsync(_merchantUser.Id, request, Token));
    }

    private CreateDashboardUserRequest NewBankUser(string username) =>
        new(username, "New", null, "Person", "9800000002", $"{username}@example.test", "active", "bank", _bankUser.OrganisationId);

    private void AddBankRole(bool active)
    {
        _db.Roles.Add(new Role(null, "Bank", DashboardRoles.Bank, null, isSystemRole: true, isActive: active));
        _db.SaveChanges();
    }

    [Fact]
    public async Task A_bank_user_gets_the_active_bank_role()
    {
        AddBankRole(active: true);

        var created = await _service.CreateAsync(_superAdmin.Id, NewBankUser("banker"), Token);

        Assert.Equal([DashboardRoles.Bank], RoleCodesOf(created.User.Id));
    }

    /// <summary>A deactivated role takes no new users, the bank role as much as the merchant ones.</summary>
    [Fact]
    public async Task No_bank_user_can_be_added_while_the_bank_role_is_deactivated()
    {
        AddBankRole(active: false);

        var error = await Assert.ThrowsAsync<ConflictException>(() =>
            _service.CreateAsync(_superAdmin.Id, NewBankUser("banker"), Token));

        // On root: the form has no role field for bank users
        Assert.Contains("deactivated", error.FieldErrors["root"]);
        Assert.False(await _db.Users.AnyAsync(u => u.Username == "banker", Token));
    }

    [Theory]
    [InlineData(DashboardRoles.SuperAdmin)]
    [InlineData(DashboardRoles.Bank)]
    public async Task A_merchant_admin_cannot_grant_a_role_outside_the_merchant_list(string roleCode)
    {
        await Assert.ThrowsAsync<ConflictException>(() => _service.CreateAsync(
            _merchantUser.Id, NewMerchantUser("climber", null, roleCode), Token));
    }

    [Theory]
    [InlineData(DashboardRoles.MerchantManager)]
    [InlineData(DashboardRoles.MerchantViewer)]
    public async Task Managers_and_viewers_cannot_change_users(string roleCode)
    {
        var staff = AddMerchantUser("staff", _merchant.Id, roleCode);

        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.CreateAsync(
            staff.Id, NewMerchantUser("another", null, DashboardRoles.MerchantViewer), Token));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.LockAsync(staff.Id, _merchantUser.Id, Token));
    }

    [Fact]
    public async Task A_merchant_admin_manages_their_own_team()
    {
        var staff = AddMerchantUser("staff", _merchant.Id, DashboardRoles.MerchantViewer);

        var locked = await _service.LockAsync(_merchantUser.Id, staff.Id, Token);
        var promoted = await _service.ChangeRoleAsync(
            _merchantUser.Id, staff.Id, new ChangeUserRoleRequest(DashboardRoles.MerchantManager), Token);

        Assert.True(locked.Locked);
        Assert.Equal(DashboardRoles.MerchantManager, promoted.RoleCode);
    }

    [Fact]
    public async Task Another_merchants_user_looks_like_they_do_not_exist()
    {
        var other = AddOtherMerchant();
        var outsider = AddMerchantUser("outsider", other.Id, DashboardRoles.MerchantViewer);

        await Assert.ThrowsAsync<NotFoundException>(() => _service.LockAsync(_merchantUser.Id, outsider.Id, Token));
        await Assert.ThrowsAsync<NotFoundException>(() => _service.ResetPasswordAsync(_merchantUser.Id, outsider.Id, Token));
        await Assert.ThrowsAsync<NotFoundException>(() => _service.ChangeRoleAsync(
            _merchantUser.Id, outsider.Id, new ChangeUserRoleRequest(DashboardRoles.Merchant), Token));
        await Assert.ThrowsAsync<NotFoundException>(() => _service.LockAsync(_merchantUser.Id, _superAdmin.Id, Token));
    }

    [Fact]
    public async Task A_merchant_admin_cannot_lock_themselves_out()
    {
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.LockAsync(_merchantUser.Id, _merchantUser.Id, Token));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.DeactivateAsync(_merchantUser.Id, _merchantUser.Id, Token));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.UpdateAsync(_merchantUser.Id, _merchantUser.Id,
            new UpdateDashboardUserRequest("himal", "Test", null, "User", "9800000001", "himal@example.test", "inactive"), Token));
    }

    [Fact]
    public async Task A_merchant_user_only_sees_their_own_merchant_in_the_options()
    {
        AddOtherMerchant();
        var organisations = NewOrganisationService();

        var mine = await organisations.ListOptionsAsync(_merchantUser.Id, Token);
        var all = await organisations.ListOptionsAsync(_superAdmin.Id, Token);

        Assert.Equal(_merchant.Id, Assert.Single(mine.Merchants).Id);
        Assert.Equal(2, all.Merchants.Count);
    }

    private Role AddCustomRole(string code, PermissionAction userActions)
    {
        var role = new Role(null, code, code, null, isSystemRole: true, isActive: true);
        _db.Roles.Add(role);
        var users = _db.Permissions.Single(p => p.Code == DashboardResources.Users);
        _db.RolePermissions.Add(new RolePermission(role.Id, users.Id, userActions));
        _db.SaveChanges();
        return role;
    }

    [Fact]
    public async Task A_custom_role_only_allows_the_actions_it_was_given()
    {
        AddCustomRole("custom-locker", PermissionAction.Read | PermissionAction.Lock);
        AddCustomRole("custom-reader", PermissionAction.Read);
        var locker = AddMerchantUser("locker", _merchant.Id, "custom-locker");
        var staff = AddMerchantUser("staff", _merchant.Id, "custom-reader");

        var locked = await _service.LockAsync(locker.Id, staff.Id, Token);

        Assert.True(locked.Locked);
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.ResetPasswordAsync(locker.Id, staff.Id, Token));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.DeactivateAsync(locker.Id, staff.Id, Token));
    }

    [Fact]
    public async Task Editing_cannot_be_used_to_deactivate_without_that_permission()
    {
        AddCustomRole("custom-editor", PermissionAction.Read | PermissionAction.Update);
        AddCustomRole("custom-reader", PermissionAction.Read);
        var editor = AddMerchantUser("editor", _merchant.Id, "custom-editor");
        var staff = AddMerchantUser("staff", _merchant.Id, "custom-reader");

        var error = await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.UpdateAsync(editor.Id, staff.Id,
            new UpdateDashboardUserRequest("staff", "Test", null, "User", "9800000001", "staff@example.test", "inactive"), Token));

        Assert.Equal("You don't have permission to change users.", error.Message);
        var renamed = await _service.UpdateAsync(editor.Id, staff.Id,
            new UpdateDashboardUserRequest("staff", "Renamed", null, "User", "9800000001", "staff@example.test", "active"), Token);
        Assert.Equal("Renamed", renamed.FirstName);
    }

    [Fact]
    public async Task Nobody_can_change_a_user_with_more_access_than_they_have()
    {
        AddCustomRole("custom-locker", PermissionAction.Read | PermissionAction.Lock);
        var locker = AddMerchantUser("locker", _merchant.Id, "custom-locker");

        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.LockAsync(locker.Id, _merchantUser.Id, Token));
    }

    [Fact]
    public async Task Nobody_can_give_a_role_with_more_access_than_their_own()
    {
        AddCustomRole("custom-adder", PermissionAction.Read | PermissionAction.Create);
        var adder = AddMerchantUser("adder", _merchant.Id, "custom-adder");

        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _service.CreateAsync(
            adder.Id, NewMerchantUser("climber", null, DashboardRoles.Merchant), Token));
        var offered = await _service.ListMerchantRolesAsync(adder.Id, Token);
        Assert.DoesNotContain(offered, r => r.Code == DashboardRoles.Merchant);
    }

    [Fact]
    public async Task Inactive_roles_cannot_be_given()
    {
        var role = AddCustomRole("custom-old", PermissionAction.Read);
        role.Deactivate();
        _db.SaveChanges();

        await Assert.ThrowsAsync<ConflictException>(() => _service.CreateAsync(
            _superAdmin.Id, NewMerchantUser("newstaff", _merchant.Id, "custom-old"), Token));
    }

    [Fact]
    public async Task Onboarding_a_merchant_creates_no_login()
    {
        var usersBefore = await _db.Users.CountAsync(Token);

        await NewOnboardingService().StartAsync(_superAdmin.Id, new MerchantCompanyRequest(
            "New Store", "MER003", "111222333", "REG-3", new DateOnly(2020, 1, 1), "9800000004", "owner@new.test"), Token);

        Assert.Equal(usersBefore, await _db.Users.CountAsync(Token));
    }

    [Fact]
    public async Task An_approved_merchants_first_admin_is_added_from_user_management()
    {
        var created = Tenant.CreateMerchant("New Store", "MER003", "111222333", "9800000004", "owner@new.test");
        _db.Tenants.Add(created);
        await _db.SaveChangesAsync(Token);

        var admin = await _service.CreateAsync(
            _superAdmin.Id, NewMerchantUser("newadmin", created.Id, DashboardRoles.Merchant), Token);

        Assert.Equal(created.Id, admin.User.MerchantId);
        Assert.Equal("Merchant Admin", admin.User.RoleName);
    }

    [Fact]
    public async Task A_merchant_still_being_onboarded_cannot_have_users_or_appear_in_dropdowns()
    {
        var draft = Tenant.StartMerchantOnboarding(
            "Draft Store", "MER-DRAFT", "444555666", "REG-1", new DateOnly(2020, 1, 1), "9800000005", "draft@store.test");
        _db.Tenants.Add(draft);
        await _db.SaveChangesAsync(Token);

        var error = await Assert.ThrowsAsync<ConflictException>(() => _service.CreateAsync(
            _superAdmin.Id, NewMerchantUser("draftadmin", draft.Id, DashboardRoles.Merchant), Token));
        Assert.Contains("merchantId", error.FieldErrors.Keys);

        var options = await NewOrganisationService().ListOptionsAsync(_superAdmin.Id, Token);
        Assert.DoesNotContain(options.Merchants, m => m.Id == draft.Id);
        Assert.Contains(options.Merchants, m => m.Id == _merchant.Id);
    }

    [Fact]
    public async Task A_merchant_still_being_onboarded_can_only_be_activated_by_approval()
    {
        var draft = Tenant.StartMerchantOnboarding(
            "Draft Store", "MER-DRAFT", "444555666", "REG-1", new DateOnly(2020, 1, 1), "9800000005", "draft@store.test");
        _db.Tenants.Add(draft);
        await _db.SaveChangesAsync(Token);

        await Assert.ThrowsAsync<ConflictException>(() =>
            NewOrganisationService().SetMerchantActiveAsync(_superAdmin.Id, draft.Id, active: true, Token));
    }

    [Fact]
    public async Task An_onboarded_merchant_can_be_deactivated_and_activated_again()
    {
        var organisations = NewOrganisationService();

        Assert.Equal("inactive", (await organisations.SetMerchantActiveAsync(_superAdmin.Id, _merchant.Id, active: false, Token)).Status);
        Assert.Equal("active", (await organisations.SetMerchantActiveAsync(_superAdmin.Id, _merchant.Id, active: true, Token)).Status);
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.Action == "merchant.deactivated", Token));
    }

    private OrganisationService NewOrganisationService() =>
        new(new EfTenantRepository(_db), new EfUserRepository(_db), new EfAuditLog(_db), new MerchantScope(new EfTenantRepository(_db)));

    private MerchantOnboardingService NewOnboardingService() =>
        new(new EfTenantRepository(_db), new EfMerchantOnboardingStore(_db), new NotConfiguredTransactionSource(), new EfAuditLog(_db),
            new EfUserRepository(_db), new MerchantScope(new EfTenantRepository(_db)));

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
    public void Viewer_sees_transactions_lending_products_and_categories_only()
    {
        var viewer = DashboardRoles.MerchantRoles.Single(r => r.Code == DashboardRoles.MerchantViewer);

        Assert.Equal([DashboardPermissions.TransactionsRead, DashboardPermissions.LendingRead, DashboardPermissions.ProductsRead,
                DashboardPermissions.CategoriesRead],
            DashboardPermissions.FromGrants(viewer.Grants));
    }

    [Fact]
    public void Manager_exports_transactions_runs_lending_and_sees_users_but_cannot_change_them()
    {
        var manager = DashboardRoles.MerchantRoles.Single(r => r.Code == DashboardRoles.MerchantManager);

        Assert.Equal(
            [DashboardPermissions.TransactionsRead, DashboardPermissions.TransactionsExport, DashboardPermissions.UsersRead,
                DashboardPermissions.LendingRead, DashboardPermissions.LendingCreate, DashboardPermissions.ProductsRead,
                DashboardPermissions.ProductsCreate, DashboardPermissions.ProductsUpdate, DashboardPermissions.CategoriesRead],
            DashboardPermissions.FromGrants(manager.Grants));
    }

    [Fact]
    public void Banks_never_get_Digital_Lending()
    {
        Assert.False(DashboardRoles.OrganisationGrants.ContainsKey(DashboardResources.Lending));
        Assert.True(PermissionCatalogue.Areas.Single(a => a.Code == DashboardResources.Lending).AllowedForMerchants);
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
