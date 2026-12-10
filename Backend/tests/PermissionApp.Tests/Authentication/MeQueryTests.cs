using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Features.Users.Credentials;
using PermissionApp.Tests.Support;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Me;
using PermissionApp.Application.Logging;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Persistence;

namespace PermissionApp.Tests.Authentication;

public sealed class MeQueryTests : IDisposable
{
    private readonly AuthHarness _h = new();
    private readonly FixedGrants _grants = new();
    private readonly MeQueryHandler _handler;
    private readonly FakeEmailSender _email = new();

    public MeQueryTests()
    {
        var db = _h.Db;
        _handler = new MeQueryHandler(
            new EfUserRepository(db),
            new EfTenantRepository(db),
            new EfUserRoleRepository(db),
            new EfRoleRepository(db),
            new EfUserBranchRepository(db),
            new EfBranchRepository(db),
            _grants,
            new NoLogging(),
            _h.Demo,
            _h.Policy,
            new CredentialsEmailAvailability(_email, Options.Create(new CredentialsEmailSettings { LoginUrl = "https://x.test/login" })));
    }

    public void Dispose() => _h.Dispose();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Me_says_whether_2fa_is_switched_on(bool enabled)
    {
        var user = await _h.AddSuperAdminAsync();
        _h.TwoFactorSettings.Enabled = enabled;

        var me = await _handler.Handle(new GetMeQuery(user.Id, null), TestContext.Current.CancellationToken);

        Assert.Equal(enabled, me!.TwoFactorAvailable);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Me_says_whether_credentials_can_be_emailed(bool configured)
    {
        var user = await _h.AddSuperAdminAsync();
        _email.IsConfigured = configured;

        var me = await _handler.Handle(new GetMeQuery(user.Id, null), TestContext.Current.CancellationToken);

        Assert.Equal(configured, me!.CredentialEmailAvailable);
    }

    [Fact]
    public async Task Super_admin_gets_every_dashboard_permission_and_no_organisation()
    {
        var user = await _h.AddSuperAdminAsync();
        _grants.Grants = PermissionCatalogue.Areas.ToDictionary(a => a.Code, _ => PermissionAction.All);

        var me = await _handler.Handle(new GetMeQuery(user.Id, null), TestContext.Current.CancellationToken);

        Assert.NotNull(me);
        Assert.Equal("super-admin", me.UserType);
        Assert.Equal("Super Admin", me.Name);
        Assert.Null(me.Organisation);
        Assert.Equal(DashboardPermissions.All.Order(), me.Permissions.Order());
    }

    [Fact]
    public async Task Bank_user_gets_their_bank_and_read_only_permissions()
    {
        var (user, tenant, _) = await _h.AddTenantUserAsync();
        _grants.Grants = new Dictionary<string, PermissionAction>(DashboardRoles.OrganisationGrants);

        var me = await _handler.Handle(new GetMeQuery(user.Id, tenant.Id), TestContext.Current.CancellationToken);

        Assert.NotNull(me);
        Assert.Equal("bank", me.UserType);
        Assert.Equal(tenant.Id, me.Organisation?.Id);
        Assert.Equal(
            new[] { DashboardPermissions.TransactionsRead, DashboardPermissions.TransactionsExport, DashboardPermissions.UsersRead }.Order(),
            me.Permissions.Order());
    }

    [Fact]
    public async Task Unknown_user_gets_nothing()
    {
        var me = await _handler.Handle(new GetMeQuery(Guid.NewGuid(), null), TestContext.Current.CancellationToken);

        Assert.Null(me);
    }

    private sealed class FixedGrants : IEffectivePermissionsResolver
    {
        public Dictionary<string, PermissionAction> Grants { get; set; } = [];

        public Task<IReadOnlyDictionary<string, PermissionAction>> ResolveAsync(Guid userId, Guid? tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<string, PermissionAction>>(Grants);

        public Task<IReadOnlyList<string>> ResolveRoleCodesAsync(Guid userId, Guid? tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);
    }

    private sealed class NoLogging : ILoggerHelper
    {
        public void LogDetail(object request, string label, object detail) { }
        public void LogDetail(object request, LogLevel level, string label, object detail) { }
    }
}
