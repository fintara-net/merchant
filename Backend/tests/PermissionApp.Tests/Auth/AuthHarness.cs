using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Features.Auth;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Auth;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.Auth;

/// <summary>
/// Wires the real login, refresh and logout handlers to real repositories over an in-memory
/// SQLite database. Only the permission lookup is stubbed.
/// </summary>
public sealed class AuthHarness : IDisposable
{
    public const string Password = "correct-horse-battery";

    private readonly SqliteConnection _connection;
    private readonly PasswordHasher<User> _hasher = new();
    private readonly StubPermissions _permissions = new();

    public AppDbContext Db { get; }
    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);
    public LoginHandler Login { get; }
    public RefreshTokenHandler Refresh { get; }
    public LogoutHandler Logout { get; }
    public ChangePasswordHandler ChangePassword { get; }

    public AuthHarness()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        Db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        Db.Database.EnsureCreated();

        var jwt = Options.Create(new JwtSettings
        {
            SecretKey = new string('k', 64),
            Issuer = "tests",
            Audience = "tests",
            AccessTokenExpirationMinutes = 15,
            RefreshTokenExpirationDays = 7
        });

        var users = new EfUserRepository(Db);
        var userTenants = new EfUserTenantRepository(Db);
        var refreshTokens = new EfRefreshTokenRepository(Db);
        var access = new AccountAccess(new EfTenantRepository(Db), userTenants);
        var tokens = new JwtTokenGenerator(jwt);

        Login = new LoginHandler(users, userTenants, _permissions, refreshTokens, _hasher, tokens, access, Clock, jwt);
        Refresh = new RefreshTokenHandler(refreshTokens, users, _permissions, tokens, access, Clock, jwt);
        Logout = new LogoutHandler(refreshTokens);
        ChangePassword = new ChangePasswordHandler(users, refreshTokens, _permissions, _hasher, tokens, access,
            new EfTransactionRunner(Db), new EfAuditLog(Db), Clock, jwt);
    }

    /// <summary>A super admin: no tenant, but holds a role.</summary>
    public async Task<User> AddSuperAdminAsync(string username = "admin", string email = "admin@fintara.test")
    {
        var user = new User(username, email, "placeholder", "Super", "Admin", null, UserType.SuperAdmin, null);
        user.SetPasswordHash(_hasher.HashPassword(user, Password));
        Db.Users.Add(user);
        await Db.SaveChangesAsync();
        _permissions.RoleCodesByUser[user.Id] = ["SUPER_ADMIN"];
        return user;
    }

    /// <summary>Gives the user an admin-made temporary password (still <see cref="Password"/>).</summary>
    public async Task MakePasswordTemporaryAsync(User user)
    {
        user.SetTemporaryPassword(_hasher.HashPassword(user, Password));
        await Db.SaveChangesAsync();
    }

    /// <summary>A user who belongs to one organisation (tenant) and has no global role.</summary>
    public async Task<(User User, Tenant Tenant, UserTenant Membership)> AddTenantUserAsync()
    {
        var tenant = Tenant.CreateBank("Nabil Bank Limited", "NARBNPKA");
        var user = new User("nabil.ops", "ops@nabil.test", "placeholder", "Nabil", "Ops", null, UserType.Bank, tenant.Id);
        user.SetPasswordHash(_hasher.HashPassword(user, Password));
        Db.Tenants.Add(tenant);
        Db.Users.Add(user);
        await Db.SaveChangesAsync();

        var membership = new UserTenant(user.Id, tenant.Id, isDefault: true, isActive: true);
        Db.UserTenants.Add(membership);
        await Db.SaveChangesAsync();
        return (user, tenant, membership);
    }

    public void Dispose()
    {
        Db.Dispose();
        _connection.Dispose();
    }

    private sealed class StubPermissions : IEffectivePermissionsResolver
    {
        public Dictionary<Guid, IReadOnlyList<string>> RoleCodesByUser { get; } = [];

        public Task<IReadOnlyDictionary<string, PermissionAction>> ResolveAsync(Guid userId, Guid? tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<string, PermissionAction>>(new Dictionary<string, PermissionAction>());

        public Task<IReadOnlyList<string>> ResolveRoleCodesAsync(Guid userId, Guid? tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult(RoleCodesByUser.GetValueOrDefault(userId, []));
    }
}
