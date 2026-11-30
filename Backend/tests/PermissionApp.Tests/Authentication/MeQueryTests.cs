using Microsoft.Extensions.Logging;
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
            _h.Demo);
    }

    public void Dispose() => _h.Dispose();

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
            new[]
            {
                DashboardPermissions.TransactionsRead, DashboardPermissions.TransactionsExport, DashboardPermissions.UsersRead,
                // Bank users issue and see their own bank's rewards (View + Issue on the Bank role)
                DashboardPermissions.RewardsRead, DashboardPermissions.RewardsCreate
            }.Order(),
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
