using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Lending.Applications;
using PermissionApp.Application.Features.Lending.Gateway;
using PermissionApp.Application.Features.Organisations;
using PermissionApp.Application.Features.Organisations.Places;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Authentication;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.Infrastructure.Persistence.Interceptors;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.Organisations;

/// <summary>
/// Merchant → branch → outlet. The tenant (a merchant-wide role) sees every outlet and can filter;
/// a branch manager sees their branch's outlets; an outlet manager sees their outlet only. Enforced
/// by the API, including when a record is asked for by its id.
/// </summary>
public sealed class OrgScopingTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private readonly FakePlusGateway _gateway = new();
    private readonly LoanApplicationService _loans;
    private readonly Tenant _kingsway;
    private readonly Branch _branchA, _branchB, _outletA1, _outletA2, _outletB1;
    private readonly Branch _himalOutlet;
    private readonly User _fintara, _tenant, _branchManager, _outletManager, _unplaced;
    private readonly Product _phone;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public OrgScopingTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .AddInterceptors(new AuditableEntitySaveChangesInterceptor(new HttpContextAccessor()))
            .Options);
        _db.Database.EnsureCreated();

        _kingsway = Tenant.CreateMerchant("Kingsway Mobiles", "MER-001", "123456789", "9800000000", "owner@kingsway.test");
        var himal = Tenant.CreateMerchant("Himal Traders", "MER-002", "987654321", "9800000001", "owner@himal.test");
        _db.Tenants.AddRange(_kingsway, himal);

        _branchA = Branch.CreateForOnboarding(_kingsway.Id, null, 0, "Branch A", "9800000010");
        _branchB = Branch.CreateForOnboarding(_kingsway.Id, null, 1, "Branch B", "9800000011");
        _outletA1 = Branch.CreateForOnboarding(_kingsway.Id, _branchA.Id, 0, "Outlet A1", "9800000012");
        _outletA2 = Branch.CreateForOnboarding(_kingsway.Id, _branchA.Id, 1, "Outlet A2", "9800000013");
        _outletB1 = Branch.CreateForOnboarding(_kingsway.Id, _branchB.Id, 0, "Outlet B1", "9800000014");
        var himalBranch = Branch.CreateForOnboarding(himal.Id, null, 0, "Himal Branch", "9800000015");
        _himalOutlet = Branch.CreateForOnboarding(himal.Id, himalBranch.Id, 0, "Himal Outlet", "9800000016");
        _db.Branches.AddRange(_branchA, _branchB, _outletA1, _outletA2, _outletB1, himalBranch, _himalOutlet);

        // Roles only set permissions; where a user works (UserBranches) sets what they see
        var admin = Role(DashboardRoles.Merchant);
        var manager = Role(DashboardRoles.MerchantManager);
        var viewer = Role(DashboardRoles.MerchantViewer);

        _fintara = User("root", UserType.SuperAdmin, null);
        _tenant = User("tenant", UserType.Merchant, _kingsway.Id);
        _branchManager = User("branch-a", UserType.Merchant, _kingsway.Id);
        _outletManager = User("outlet-a1", UserType.Merchant, _kingsway.Id);
        _unplaced = User("viewer-everywhere", UserType.Merchant, _kingsway.Id);
        _db.UserRoles.AddRange(
            new UserRole(_tenant.Id, _kingsway.Id, admin.Id),
            new UserRole(_branchManager.Id, _kingsway.Id, manager.Id),
            new UserRole(_outletManager.Id, _kingsway.Id, manager.Id),
            new UserRole(_unplaced.Id, _kingsway.Id, viewer.Id));
        _db.UserBranches.AddRange(
            new UserBranch(_branchManager.Id, _kingsway.Id, _branchA.Id, isActive: true),
            new UserBranch(_outletManager.Id, _kingsway.Id, _outletA1.Id, isActive: true));

        var tvs = new ProductCategory("tv", "Televisions", needsImei: false);
        _db.ProductCategories.Add(tvs);
        _phone = new Product(null, tvs.Id, "LG-55UHD", "LG 55\" UHD Smart TV", "LG", 112_499m, null, []);
        _db.Products.Add(_phone);
        _db.SaveChanges();

        var protector = new AesGcmSecretProtector(Options.Create(new TwoFactorSettings
        {
            EncryptionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            Issuer = "Fintara"
        }));
        _loans = new LoanApplicationService(
            new EfLoanStore(_db), _gateway,
            new SaleMerchant(new EfTenantRepository(_db), new EfBranchRepository(_db)),
            new EfProductStore(_db),
            new EfUserRepository(_db), new EfTenantRepository(_db), protector, new EfAuditLog(_db),
            new EfTransactionRunner(_db), new MemoryFileStorage(), _clock, new OrgScopeService(new EfOrgPlaceStore(_db)), Options.Create(new VccSettings()));
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private Role Role(string code)
    {
        var role = new Role(null, code, code, null, isSystemRole: true, isActive: true);
        _db.Roles.Add(role);
        return role;
    }

    private User User(string username, UserType type, Guid? organisationId)
    {
        var user = new User(username, $"{username}@example.test", "hash", "Test", "User", "9800000009", type, organisationId);
        _db.Users.Add(user);
        return user;
    }

    private Task<LoanApplicationResponse> ApplyAsync(User by, Branch? outlet) =>
        _loans.CreateAsync(by.Id, new NewLoanApplicationRequest(
            _phone.Id, 6, "BANK001", "00115161234", "Ram Bahadur Thapa", "9841234521", null, outlet?.Id), Token);

    private async Task<IReadOnlyList<string>> ListedAsync(User by, Guid? branchId = null, Guid? outletId = null) =>
        (await _loans.ListAsync(by.Id, new LoanListQuery(null, null, null, null, null, null, null, null, null, null, null, null,
            BranchId: branchId, OutletId: outletId), Token)).Items.Select(i => i.Outlet!.Name).Order().ToList();

    /// <summary>One loan at each Kingsway outlet, made by the tenant</summary>
    private async Task<(LoanApplicationResponse A1, LoanApplicationResponse A2, LoanApplicationResponse B1)> OneLoanPerOutletAsync() =>
        (await ApplyAsync(_tenant, _outletA1), await ApplyAsync(_tenant, _outletA2), await ApplyAsync(_tenant, _outletB1));

    [Fact]
    public async Task The_gateway_is_told_the_merchant_code_and_outlet_code_of_the_sale()
    {
        _db.Terminals.AddRange(new Terminal(_outletA1.Id, "TID-0002"), new Terminal(_outletA1.Id, "TID-0001"));
        await _db.SaveChangesAsync(Token);

        await ApplyAsync(_tenant, _outletA1);
        var withTerminals = _gateway.LastOtp!.Value.Merchant;
        await ApplyAsync(_tenant, _outletA2);
        var withoutTerminals = _gateway.LastOtp!.Value.Merchant;

        Assert.Equal(new GatewayMerchant("MER-001", _outletA1.Code, "Kingsway Mobiles", null), withTerminals);
        Assert.Equal(new GatewayMerchant("MER-001", _outletA2.Code, "Kingsway Mobiles", null), withoutTerminals);
    }

    // ── Who sees what ──────────────────────────────────────────

    [Fact]
    public async Task The_tenant_sees_every_outlet_and_filters_by_branch_and_outlet()
    {
        await OneLoanPerOutletAsync();

        Assert.Equal(["Outlet A1", "Outlet A2", "Outlet B1"], await ListedAsync(_tenant));
        Assert.Equal(["Outlet A1", "Outlet A2"], await ListedAsync(_tenant, branchId: _branchA.Id));
        Assert.Equal(["Outlet B1"], await ListedAsync(_tenant, outletId: _outletB1.Id));
    }

    [Fact]
    public async Task A_branch_manager_sees_their_branch_and_its_outlets_only()
    {
        await OneLoanPerOutletAsync();

        Assert.Equal(["Outlet A1", "Outlet A2"], await ListedAsync(_branchManager));
        Assert.Equal(["Outlet A2"], await ListedAsync(_branchManager, outletId: _outletA2.Id));
        var summary = await _loans.SummaryAsync(_branchManager.Id, Token);
        Assert.Equal(2, summary.Today.Started);
    }

    [Fact]
    public async Task An_outlet_manager_sees_only_their_outlet()
    {
        await OneLoanPerOutletAsync();

        Assert.Equal(["Outlet A1"], await ListedAsync(_outletManager));
        Assert.Equal(1, (await _loans.SummaryAsync(_outletManager.Id, Token)).Today.Started);
    }

    [Fact]
    public async Task A_filter_outside_the_callers_scope_returns_nothing()
    {
        await OneLoanPerOutletAsync();

        Assert.Empty(await ListedAsync(_outletManager, outletId: _outletB1.Id));
        Assert.Empty(await ListedAsync(_branchManager, branchId: _branchB.Id));
        // Another merchant's outlet, asked for by the tenant
        Assert.Empty(await ListedAsync(_tenant, outletId: _himalOutlet.Id));
    }

    [Fact]
    public async Task A_user_who_works_nowhere_in_particular_sees_the_whole_merchant()
    {
        await OneLoanPerOutletAsync();

        Assert.Equal(["Outlet A1", "Outlet A2", "Outlet B1"], await ListedAsync(_unplaced));
    }

    [Fact]
    public async Task The_same_role_sees_less_when_placed_at_a_branch()
    {
        await OneLoanPerOutletAsync();
        _db.UserBranches.Add(new UserBranch(_unplaced.Id, _kingsway.Id, _branchB.Id, isActive: true));
        await _db.SaveChangesAsync(Token);

        Assert.Equal(["Outlet B1"], await ListedAsync(_unplaced));
    }

    [Fact]
    public async Task Fintara_sees_every_outlet()
    {
        await OneLoanPerOutletAsync();

        Assert.Equal(["Outlet A1", "Outlet A2", "Outlet B1"], await ListedAsync(_fintara));
    }

    // ── Asking for a record by its id ──────────────────────────

    [Fact]
    public async Task Opening_another_outlets_loan_is_not_found()
    {
        var (a1, a2, b1) = await OneLoanPerOutletAsync();

        Assert.Equal(a1.Id, (await _loans.GetAsync(_outletManager.Id, a1.Id, Token)).Id);
        await Assert.ThrowsAsync<NotFoundException>(() => _loans.GetAsync(_outletManager.Id, a2.Id, Token));
        await Assert.ThrowsAsync<NotFoundException>(() => _loans.GetAsync(_branchManager.Id, b1.Id, Token));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            _loans.CancelAsync(_outletManager.Id, a2.Id, new CancelLoanRequest(null), Token));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            _loans.DocumentAsync(_outletManager.Id, a2.Id, "doi", Token));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            _loans.VerifyOtpAsync(_branchManager.Id, b1.Id, new VerifyOtpRequest("123456"), Token));
    }

    // ── Which outlet a new application belongs to ──────────────

    [Fact]
    public async Task An_outlet_managers_application_is_at_their_outlet()
    {
        var created = await ApplyAsync(_outletManager, outlet: null);
        Assert.Equal(_outletA1.Id, created.Outlet!.Id);

        await Assert.ThrowsAsync<ConflictException>(() => ApplyAsync(_outletManager, _outletA2));
    }

    [Fact]
    public async Task A_branch_manager_applies_at_one_of_their_outlets()
    {
        Assert.Equal(_outletA2.Id, (await ApplyAsync(_branchManager, _outletA2)).Outlet!.Id);

        var missing = await Assert.ThrowsAsync<ConflictException>(() => ApplyAsync(_branchManager, outlet: null));
        Assert.True(missing.FieldErrors.ContainsKey("outletId"));
        var elsewhere = await Assert.ThrowsAsync<ConflictException>(() => ApplyAsync(_branchManager, _outletB1));
        Assert.True(elsewhere.FieldErrors.ContainsKey("outletId"));
    }

    [Fact]
    public async Task The_tenant_picks_one_of_the_merchants_outlets()
    {
        var missing = await Assert.ThrowsAsync<ConflictException>(() => ApplyAsync(_tenant, outlet: null));
        Assert.True(missing.FieldErrors.ContainsKey("outletId"));
        // A branch isn't an outlet, and another merchant's outlet isn't theirs
        await Assert.ThrowsAsync<ConflictException>(() => ApplyAsync(_tenant, _branchA));
        await Assert.ThrowsAsync<ConflictException>(() => ApplyAsync(_tenant, _himalOutlet));

        Assert.Equal("Outlet B1", (await ApplyAsync(_tenant, _outletB1)).Outlet!.Name);
    }

    // ── Onboarding can't pull an outlet from under its loans ───

    [Fact]
    public async Task An_outlet_with_loans_cant_be_removed_or_moved_by_onboarding()
    {
        await ApplyAsync(_tenant, _outletA2);
        var store = new EfMerchantOnboardingStore(_db);

        // Outlet A2 left out: it would be deleted
        var error = await Assert.ThrowsAsync<ConflictException>(() => store.SaveOutletsAsync(_kingsway.Id,
        [
            new BranchInput(_branchA.Id, "Branch A", "9800000010", [new OutletInput(_outletA1.Id, "Outlet A1", "9800000012", [])]),
            new BranchInput(_branchB.Id, "Branch B", "9800000011", [new OutletInput(_outletB1.Id, "Outlet B1", "9800000014", [])])
        ], Token));
        Assert.Contains("Outlet A2", error.FieldErrors["branches"]);

        _db.ChangeTracker.Clear();
        Assert.Equal(5, await _db.Branches.CountAsync(b => b.TenantId == _kingsway.Id, Token));
    }

    // ── The places pickers and filters offer ───────────────────

    private OrgPlacesService Places() => new(new EfUserRepository(_db), new OrgScopeService(new EfOrgPlaceStore(_db)));

    private static IEnumerable<string> Names(OrgPlacesResponse places) =>
        places.Branches.SelectMany(b => b.Outlets.Select(o => $"{b.Name}/{o.Name}").Prepend(b.Name));

    [Fact]
    public async Task Each_user_is_offered_only_the_places_they_see()
    {
        var tenant = await Places().ForAsync(_tenant.Id, null, Token);
        Assert.Equal(["Branch A", "Branch A/Outlet A1", "Branch A/Outlet A2", "Branch B", "Branch B/Outlet B1"], Names(tenant));
        Assert.Equal(("merchant", (Guid?)null, (Guid?)null), (tenant.Level, tenant.BranchId, tenant.OutletId));

        var branch = await Places().ForAsync(_branchManager.Id, null, Token);
        Assert.Equal(["Branch A", "Branch A/Outlet A1", "Branch A/Outlet A2"], Names(branch));
        Assert.Equal(("branch", (Guid?)_branchA.Id, (Guid?)null), (branch.Level, branch.BranchId, branch.OutletId));

        var outlet = await Places().ForAsync(_outletManager.Id, null, Token);
        Assert.Equal(["Branch A", "Branch A/Outlet A1"], Names(outlet));
        Assert.Equal(("outlet", (Guid?)_branchA.Id, (Guid?)_outletA1.Id), (outlet.Level, outlet.BranchId, outlet.OutletId));

        Assert.Equal(5, Names(await Places().ForAsync(_unplaced.Id, null, Token)).Count());
    }

    [Fact]
    public async Task Only_fintara_can_ask_for_another_merchants_places()
    {
        Assert.Equal(5, Names(await Places().ForAsync(_fintara.Id, _kingsway.Id, Token)).Count());
        Assert.Empty((await Places().ForAsync(_fintara.Id, null, Token)).Branches);
        // A merchant user asking for another merchant gets their own instead
        var himal = _himalOutlet.TenantId;
        Assert.DoesNotContain(Names(await Places().ForAsync(_tenant.Id, himal, Token)), n => n.Contains(_himalOutlet.Name));
    }

    [Fact]
    public async Task An_outlet_with_users_cant_be_removed_by_onboarding()
    {
        var store = new EfMerchantOnboardingStore(_db);

        // Outlet A1 (the outlet manager's) left out: it would be deleted, and its user would see everything
        var error = await Assert.ThrowsAsync<ConflictException>(() => store.SaveOutletsAsync(_kingsway.Id,
        [
            new BranchInput(_branchA.Id, "Branch A", "9800000010", [new OutletInput(_outletA2.Id, "Outlet A2", "9800000013", [])]),
            new BranchInput(_branchB.Id, "Branch B", "9800000011", [new OutletInput(_outletB1.Id, "Outlet B1", "9800000014", [])])
        ], Token));
        Assert.Contains("Outlet A1", error.FieldErrors["branches"]);

        _db.ChangeTracker.Clear();
        Assert.True(await _db.UserBranches.AnyAsync(ub => ub.UserId == _outletManager.Id && ub.BranchId == _outletA1.Id, Token));
    }
}
