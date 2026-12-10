using PermissionApp.Tests.Support;
using PermissionApp.Application.Features.Users.Credentials;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Organisations;
using PermissionApp.Application.Features.Organisations.Places;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.Infrastructure.Transactions;

namespace PermissionApp.Tests.Organisations;

/// <summary>A merchant onboards its own merchants: it sees only those, and Fintara approves.</summary>
public sealed class SubMerchantTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly MerchantOnboardingService _onboarding;
    private readonly OrganisationService _organisations;
    private readonly DashboardUserService _users;
    private readonly Tenant _distributor;
    private readonly Tenant _otherMerchant;
    private readonly User _superAdmin;
    private readonly User _distributorAdmin;
    private readonly User _otherAdmin;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public SubMerchantTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var tenants = new EfTenantRepository(_db);
        var users = new EfUserRepository(_db);
        var scope = new MerchantScope(tenants);
        var roles = new EfRoleRepository(_db);
        var userRoles = new EfUserRoleRepository(_db);
        var rolePermissions = new EfRolePermissionRepository(_db);
        var permissions = new EfPermissionRepository(_db);
        _onboarding = new MerchantOnboardingService(
            tenants, new EfMerchantOnboardingStore(_db), new NotConfiguredTransactionSource(), new EfAuditLog(_db), users, scope,
            new MemoryFileStorage(), TimeProvider.System, Microsoft.Extensions.Logging.Abstractions.NullLogger<MerchantOnboardingService>.Instance);
        _organisations = new OrganisationService(tenants, users, new EfAuditLog(_db), scope);
        _users = new DashboardUserService(
            users, tenants, new EfUserTenantRepository(_db), userRoles, roles,
            new EfRefreshTokenRepository(_db), new EfRecoveryCodeRepository(_db), new SuperAdminGuard(roles, userRoles),
            new EffectivePermissionsResolver(userRoles, rolePermissions, permissions, roles, new EfUserRepository(_db)), rolePermissions, permissions,
            new PasswordHasher<User>(), new EfTransactionRunner(_db), new EfAuditLog(_db), TimeProvider.System, scope, new OrgScopeService(new EfOrgPlaceStore(_db)),
            new EfOutbox(_db, TimeProvider.System),
            new CredentialsEmailAvailability(new FakeEmailSender { IsConfigured = false }, Options.Create(new CredentialsEmailSettings())));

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

        _distributor = Tenant.CreateMerchant("Kingsway Distributors", "MER-001", "123456789", "9800000000", "owner@kingsway.test");
        _otherMerchant = Tenant.CreateMerchant("Himal Traders", "MER-002", "987654321", "9800000001", "owner@himal.test");
        _db.Tenants.AddRange(_distributor, _otherMerchant);

        _superAdmin = NewUser("root", UserType.SuperAdmin, null);
        _distributorAdmin = NewUser("kingsway", UserType.Merchant, _distributor.Id);
        _otherAdmin = NewUser("himal", UserType.Merchant, _otherMerchant.Id);
        _db.Users.AddRange(_superAdmin, _distributorAdmin, _otherAdmin);
        _db.SaveChanges();

        var admin = _db.Roles.Single(r => r.Code == DashboardRoles.Merchant);
        _db.UserRoles.AddRange(
            new UserRole(_distributorAdmin.Id, _distributor.Id, admin.Id),
            new UserRole(_otherAdmin.Id, _otherMerchant.Id, admin.Id));
        _db.SaveChanges();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static User NewUser(string username, UserType type, Guid? organisationId) =>
        new(username, $"{username}@example.test", "hash", "Test", "User", "9800000009", type, organisationId);

    private static MerchantCompanyRequest Company(string code, string pan) =>
        new("Retail Shop Pvt Ltd", code, pan, "REG-2071/72", new DateOnly(2015, 4, 14), "9800000002", "shop@retail.test");

    private static ContactInput Person(string name) => new(name, "9800000020", $"{name.ToLowerInvariant()}@retail.test");

    private static AccountInput Account(string number = "0123456789012") =>
        new(null, "Nabil Bank", "Retail Shop Pvt Ltd", number, "Kathmandu", OnboardingFiles.Keep);

    private async Task<Guid> StartAsync(User actor, string code = "MER-010", string pan = "555666777") =>
        (await _onboarding.StartAsync(actor.Id, Company(code, pan), Token)).Id;

    /// <summary>Every step filled in by the actor, then submitted and approved by Fintara.</summary>
    private async Task<Guid> OnboardAndApproveAsync(User actor)
    {
        var id = await StartAsync(actor);
        await _onboarding.SaveShareholdersAsync(actor.Id, id, new ShareholdersRequest(
            [new ShareholderInput("Owner", 100, "9800000010", "owner@retail.test")],
            await _onboarding.UploadAsync(actor.Id, id, "registration"), await _onboarding.UploadAsync(actor.Id, id, "pan-vat")), Token);
        await _onboarding.SaveContactsAsync(actor.Id, id, new ContactsRequest(Person("Sita"), Person("Ram"), Person("Gita")), Token);
        await _onboarding.SaveOutletsAsync(actor.Id, id, new OutletsRequest(
            [new BranchInput(null, "Kathmandu", "01-4412345", [new OutletInput(null, "New Road", "9800000030", [])])]), Token);
        await _onboarding.SaveBusinessAsync(actor.Id, id, new BusinessRequest("private-limited", "retail"), Token);
        await _onboarding.SaveSettlementAsync(actor.Id, id,
            new SettlementRequest(Account() with { Cheque = await _onboarding.UploadAsync(actor.Id, id, "cheque") }, []), Token);
        await _onboarding.SubmitAsync(actor.Id, id, Token);
        await _onboarding.ApproveAsync(_superAdmin.Id, id, Token);
        return id;
    }

    private Guid? ParentOf(Guid id) => _db.Tenants.AsNoTracking().Single(t => t.Id == id).ParentMerchantId;

    // ── Onboarding ─────────────────────────────────────────────

    [Fact]
    public async Task A_merchant_onboards_its_own_merchant_and_fintara_onboards_independent_ones()
    {
        var sub = await StartAsync(_distributorAdmin);
        var independent = await StartAsync(_superAdmin, "MER-011", "444555666");

        Assert.Equal(_distributor.Id, ParentOf(sub));
        Assert.Null(ParentOf(independent));
    }

    [Fact]
    public async Task A_merchant_sees_only_the_merchants_it_onboarded()
    {
        var sub = await StartAsync(_distributorAdmin);

        var mine = await _organisations.ListMerchantsAsync(_distributorAdmin.Id, Token);
        var theirs = await _organisations.ListMerchantsAsync(_otherAdmin.Id, Token);
        var everyone = await _organisations.ListMerchantsAsync(_superAdmin.Id, Token);

        Assert.Equal([sub], mine.Select(m => m.Id));
        Assert.Empty(theirs);
        Assert.Equal(3, everyone.Count);
    }

    [Fact]
    public async Task Merchants_outside_the_scope_are_not_found()
    {
        var sub = await StartAsync(_distributorAdmin);

        // Another merchant's sub-merchant, a stranger, and its own merchant
        await Assert.ThrowsAsync<NotFoundException>(() => _onboarding.GetAsync(_otherAdmin.Id, sub, Token));
        await Assert.ThrowsAsync<NotFoundException>(() => _onboarding.GetAsync(_distributorAdmin.Id, _otherMerchant.Id, Token));
        await Assert.ThrowsAsync<NotFoundException>(() => _onboarding.GetAsync(_distributorAdmin.Id, _distributor.Id, Token));
        await Assert.ThrowsAsync<NotFoundException>(() => _onboarding.SaveBusinessAsync(
            _otherAdmin.Id, sub, new BusinessRequest("private-limited", "retail"), Token));

        Assert.Equal(sub, (await _onboarding.GetAsync(_distributorAdmin.Id, sub, Token)).Id);
    }

    [Fact]
    public async Task Only_fintara_approves_activates_and_deactivates()
    {
        var sub = await StartAsync(_distributorAdmin);

        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _onboarding.ApproveAsync(_distributorAdmin.Id, sub, Token));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            _organisations.SetMerchantActiveAsync(_distributorAdmin.Id, _distributor.Id, active: false, Token));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            _organisations.SetMerchantActiveAsync(_otherAdmin.Id, _otherMerchant.Id, active: false, Token));
    }

    [Fact]
    public async Task After_approval_only_fintara_changes_the_settlement_accounts()
    {
        var sub = await OnboardAndApproveAsync(_distributorAdmin);

        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _onboarding.SaveSettlementAsync(
            _distributorAdmin.Id, sub, new SettlementRequest(Account("9999999999999"), []), Token));
        await _onboarding.SaveSettlementAsync(_superAdmin.Id, sub, new SettlementRequest(Account("9999999999999"), []), Token);
        // Nor upload a new cheque copy for them
        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            _onboarding.UploadAsync(_distributorAdmin.Id, sub, "cheque", OnboardingFiles.Pdf(), Token));

        // Other details stay editable by the merchant that onboarded it
        var edited = await _onboarding.SaveBusinessAsync(_distributorAdmin.Id, sub, new BusinessRequest("partnership", "retail"), Token);
        Assert.Equal("partnership", edited.Business!.BusinessType);
    }

    // ── Users and dropdowns ────────────────────────────────────

    [Fact]
    public async Task A_merchant_admin_manages_users_of_its_own_merchants_only()
    {
        var sub = await OnboardAndApproveAsync(_distributorAdmin);

        await _users.CreateAsync(_distributorAdmin.Id, new CreateDashboardUserRequest(
            "shopkeeper", "Shop", null, "Keeper", "9800000040", "shop@retail.test", "active", "merchant", null, sub,
            DashboardRoles.MerchantViewer), Token);
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _users.CreateAsync(_distributorAdmin.Id,
            new CreateDashboardUserRequest("intruder", "In", null, "Truder", "9800000041", "in@other.test", "active", "merchant",
                null, _otherMerchant.Id, DashboardRoles.MerchantViewer), Token));

        var listed = await _users.ListAsync(_distributorAdmin.Id, null, null, 1, 50, Token);
        Assert.Equal(["kingsway", "shopkeeper"], listed.Items.Select(u => u.Username).Order());

        await Assert.ThrowsAsync<NotFoundException>(() => _users.ChangeRoleAsync(
            _distributorAdmin.Id, _otherAdmin.Id, new ChangeUserRoleRequest(DashboardRoles.MerchantViewer), Token));
    }

    [Fact]
    public async Task Dropdowns_offer_a_merchant_its_own_merchant_and_the_ones_it_onboarded()
    {
        var sub = await OnboardAndApproveAsync(_distributorAdmin);
        await StartAsync(_distributorAdmin, "MER-012", "777888999"); // still a draft, so not offered

        var options = await _organisations.ListOptionsAsync(_distributorAdmin.Id, Token);

        Assert.Equal(new[] { _distributor.Id, sub }.Order(), options.Merchants.Select(m => m.Id).Order());
    }
}
