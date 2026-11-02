using Microsoft.Extensions.Logging;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Me;
using PermissionApp.Application.Logging;
using PermissionApp.Domain.Entities;
using PermissionApp.Infrastructure.Persistence;

namespace PermissionApp.Tests.Auth;

public sealed class MeQueryTests : IDisposable
{
    private readonly AuthHarness _h = new();
    private readonly MeQueryHandler _handler;

    public MeQueryTests()
    {
        var db = _h.Db;
        var roles = new EfRoleRepository(db);
        var userRoles = new EfUserRoleRepository(db);
        _handler = new MeQueryHandler(
            new EfUserRepository(db),
            new EfTenantRepository(db),
            userRoles,
            roles,
            new EfUserBranchRepository(db),
            new EfBranchRepository(db),
            new EfMenuRepository(db),
            null!,
            new NoLogging(),
            new SuperAdminGuard(roles, userRoles));
    }

    public void Dispose() => _h.Dispose();

    private async Task<User> AddSeededSuperAdminAsync()
    {
        var user = await _h.AddSuperAdminAsync();
        var role = new Role(null, "Super Admin", "super-admin", null, isSystemRole: true, isActive: true);
        _h.Db.Roles.Add(role);
        _h.Db.UserRoles.Add(new UserRole(user.Id, null, role.Id));
        await _h.Db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return user;
    }

    [Fact]
    public async Task Super_admin_gets_every_dashboard_permission_and_no_organisation()
    {
        var user = await AddSeededSuperAdminAsync();

        var me = await _handler.Handle(new GetMeQuery(user.Id, null), TestContext.Current.CancellationToken);

        Assert.NotNull(me);
        Assert.Equal("super-admin", me.UserType);
        Assert.Equal("Super Admin", me.Name);
        Assert.Equal(user.Email, me.Email);
        Assert.Null(me.Organisation);
        Assert.Equal(DashboardPermissions.All, me.Permissions);
    }

    [Fact]
    public async Task Other_accounts_are_refused_until_their_type_exists()
    {
        var (user, tenant, _) = await _h.AddTenantUserAsync();

        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            _handler.Handle(new GetMeQuery(user.Id, tenant.Id), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Unknown_user_gets_nothing()
    {
        var me = await _handler.Handle(new GetMeQuery(Guid.NewGuid(), null), TestContext.Current.CancellationToken);

        Assert.Null(me);
    }

    private sealed class NoLogging : ILoggerHelper
    {
        public void LogDetail(object request, string label, object detail) { }
        public void LogDetail(object request, LogLevel level, string label, object detail) { }
    }
}
