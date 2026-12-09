using System.Reflection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Roles;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Persistence;

namespace PermissionApp.Tests.Authorization;

/// <summary>What a user may do: the super admin by code (emptying its role can't lock Fintara out), everyone else by their roles.</summary>
public sealed class EffectivePermissionsTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly EffectivePermissionsResolver _resolver;
    private readonly User _superAdmin;
    private readonly User _merchantUser;
    private readonly Role _superAdminRole;
    private readonly Role _viewer;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public EffectivePermissionsTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        _resolver = NewResolver();

        var permissions = PermissionCatalogue.Areas
            .Select(a => new Permission(a.Code, a.Name, a.Name, null, isSystemPermission: true, isActive: true))
            .ToList();
        _db.Permissions.AddRange(permissions);

        _superAdminRole = new Role(null, "Super Admin", DashboardRoles.SuperAdmin, null, isSystemRole: true, isActive: true);
        _viewer = new Role(null, "Viewer", DashboardRoles.MerchantViewer, null, isSystemRole: true, isActive: true);
        _db.Roles.AddRange(_superAdminRole, _viewer);
        _db.RolePermissions.AddRange(permissions.Select(p => new RolePermission(_superAdminRole.Id, p.Id, PermissionAction.All)));
        _db.RolePermissions.Add(new RolePermission(_viewer.Id,
            permissions.Single(p => p.Code == DashboardResources.Transactions).Id, PermissionAction.Read));

        var merchant = Tenant.CreateMerchant("Himal Traders", "MER001", "123456789", "9800000000", "owner@himal.test");
        _db.Tenants.Add(merchant);
        _superAdmin = new User("root", "root@example.test", "hash", "Super", "Admin", null, UserType.SuperAdmin, null);
        _merchantUser = new User("himal", "himal@example.test", "hash", "Test", "User", "9800000001", UserType.Merchant, merchant.Id);
        _db.Users.AddRange(_superAdmin, _merchantUser);
        _db.UserRoles.Add(new UserRole(_superAdmin.Id, null, _superAdminRole.Id));
        _db.UserRoles.Add(new UserRole(_merchantUser.Id, merchant.Id, _viewer.Id));
        _db.SaveChanges();
    }

    private EffectivePermissionsResolver NewResolver() => new(
        new EfUserRoleRepository(_db),
        new EfRolePermissionRepository(_db),
        new EfPermissionRepository(_db),
        new EfRoleRepository(_db),
        new EfUserRepository(_db));

    [Fact]
    public async Task Super_admin_keeps_full_access_with_no_permission_rows()
    {
        _db.RolePermissions.RemoveRange(_db.RolePermissions.Where(rp => rp.RoleId == _superAdminRole.Id));
        await _db.SaveChangesAsync(Token);

        var permissions = new PermissionService(_resolver);

        foreach (var area in PermissionCatalogue.Areas)
        {
            Assert.True(await permissions.HasPermissionAsync(_superAdmin.Id, null, area.Code, PermissionAction.Update, Token),
                $"super admin lost {area.Code}");
        }
        var service = new RoleManagementService(new EfRoleRepository(_db), new EfRolePermissionRepository(_db),
            new EfPermissionRepository(_db), new EfUserRoleRepository(_db), new EfUserRepository(_db),
            new EfTransactionRunner(_db), new EfAuditLog(_db));
        var edited = await service.UpdateAsync(_superAdmin.Id, _viewer.Id, new SaveRoleRequest("Viewer", null,
            new Dictionary<string, IReadOnlyList<string>> { [DashboardResources.Transactions] = ["read", "export"] }), Token);
        Assert.Equal(["read", "export"], edited.Permissions[DashboardResources.Transactions]);
    }

    [Fact]
    public async Task Other_users_still_get_only_what_their_role_grants()
    {
        var granted = await _resolver.ResolveAsync(_merchantUser.Id, _merchantUser.OrganisationId, Token);

        Assert.Equal([DashboardResources.Transactions], granted.Keys);
        Assert.Equal(PermissionAction.Read, granted[DashboardResources.Transactions]);
    }

    /// <summary>Products, Categories and Brands are one list shared by every merchant: merchant roles start with View.</summary>
    [Theory]
    [InlineData(DashboardResources.Products)]
    [InlineData(DashboardResources.ProductCategories)]
    [InlineData(DashboardResources.ProductBrands)]
    public void Merchant_roles_start_with_the_catalogue_view_only(string area)
    {
        Assert.All(DashboardRoles.MerchantRoles, role =>
            Assert.Equal(PermissionAction.Read, role.Grants.GetValueOrDefault(area)));
        // The super admin can still give a merchant role more: every action stays in the matrix
        var definition = PermissionCatalogue.Areas.Single(a => a.Code == area);
        Assert.True(definition.AllowedForMerchants);
        Assert.Equal(["read", "create", "update", "delete"], definition.Actions.Select(a => a.Key));
    }

    [Theory]
    [InlineData(DashboardResources.ProductCategories)]
    [InlineData(DashboardResources.ProductBrands)]
    public async Task Catalogue_writes_follow_the_role(string area)
    {
        var permission = _db.Permissions.Single(p => p.Code == area);
        var grant = new RolePermission(_viewer.Id, permission.Id, PermissionAction.Read);
        _db.RolePermissions.Add(grant);
        await _db.SaveChangesAsync(Token);
        var permissions = new PermissionService(_resolver);
        Task<bool> Can(PermissionAction action) => permissions.HasPermissionAsync(
            _merchantUser.Id, _merchantUser.OrganisationId, area, action, Token);

        Assert.True(await Can(PermissionAction.Read));
        Assert.False(await Can(PermissionAction.Create));
        Assert.False(await Can(PermissionAction.Update));
        Assert.False(await Can(PermissionAction.Delete));

        grant.Grant(PermissionAction.Update);
        await _db.SaveChangesAsync(Token);

        Assert.True(await Can(PermissionAction.Update));
        Assert.False(await Can(PermissionAction.Delete));
    }

    /// <summary>Counts user lookups, to keep permission checks from querying the user again and again.</summary>
    public class CountingUsers : DispatchProxy
    {
        public IUserRepository Inner { get; set; } = null!;
        public int Lookups { get; private set; }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method!.Name == nameof(IUserRepository.GetByIdAsync)) Lookups++;
            return method.Invoke(Inner, args);
        }
    }

    [Fact]
    public async Task One_request_looks_the_user_up_once_however_many_checks_it_makes()
    {
        var users = DispatchProxy.Create<IUserRepository, CountingUsers>();
        var counter = (CountingUsers)(object)users;
        counter.Inner = new EfUserRepository(_db);
        // One resolver per request (it is scoped)
        var resolver = new EffectivePermissionsResolver(new EfUserRoleRepository(_db), new EfRolePermissionRepository(_db),
            new EfPermissionRepository(_db), new EfRoleRepository(_db), users);

        await resolver.ResolveAsync(_superAdmin.Id, null, Token);
        await resolver.ResolveAsync(_superAdmin.Id, null, Token);
        await resolver.ResolveAsync(_merchantUser.Id, _merchantUser.OrganisationId, Token);
        await resolver.ResolveAsync(_merchantUser.Id, _merchantUser.OrganisationId, Token);

        Assert.Equal(2, counter.Lookups);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
