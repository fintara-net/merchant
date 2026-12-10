using PermissionApp.Application.Features.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Authentication;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.Authentication;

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

    /// <summary>"demo-merchant" is a demo account: no 2FA required</summary>
    public DemoAccounts Demo { get; } = new(Options.Create(new DemoAccountSettings { Usernames = [" Demo-Merchant ", ""] }));
    public LoginHandler Login { get; }
    public RefreshTokenHandler Refresh { get; }
    public LogoutHandler Logout { get; }
    public ChangePasswordHandler ChangePassword { get; }
    public TwoFactorLoginHandler TwoFactorLogin { get; }
    public ISecretProtector Protector { get; }
    public TwoFactorService TwoFactor { get; }

    /// <summary>Change these in a test: TwoFactor:Enabled and TwoFactor:StepUpMinutes</summary>
    public TwoFactorSettings TwoFactorSettings { get; }
    public TwoFactorPolicy Policy { get; }
    public StepUpCheck StepUp { get; }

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
        var sessions = new SessionIssuer(refreshTokens, tokens, jwt);
        var recoveryCodes = new EfRecoveryCodeRepository(Db);
        TwoFactorSettings = new TwoFactorSettings
        {
            EncryptionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            Issuer = "Fintara"
        };
        var twoFactorSettings = Options.Create(TwoFactorSettings);
        Protector = new AesGcmSecretProtector(twoFactorSettings);
        Policy = new TwoFactorPolicy(twoFactorSettings, Demo);
        StepUp = new StepUpCheck(users, refreshTokens, Policy, Clock);

        Login = new LoginHandler(users, userTenants, _permissions, sessions, _hasher, tokens, access, Policy, Clock);
        Refresh = new RefreshTokenHandler(refreshTokens, users, _permissions, tokens, access, Clock, jwt);
        Logout = new LogoutHandler(refreshTokens);
        ChangePassword = new ChangePasswordHandler(users, refreshTokens, _permissions, _hasher, tokens, access,
            new EfTransactionRunner(Db), new EfAuditLog(Db), Clock, jwt);
        TwoFactorLogin = new TwoFactorLoginHandler(tokens, users, recoveryCodes, _permissions, Protector, access, sessions,
            new EfTransactionRunner(Db), new EfAuditLog(Db), Policy, Clock);
        TwoFactor = new TwoFactorService(users, recoveryCodes, refreshTokens, _permissions, Protector, _hasher, access, sessions,
            new EfTransactionRunner(Db), new EfAuditLog(Db), Clock, twoFactorSettings, Policy);
    }

    /// <summary>The session (refresh token row) an access token belongs to</summary>
    public static Guid SessionIdOf(LoginResult session) =>
        Guid.Parse(new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(session.AccessToken)
            .Claims.Single(c => c.Type == "session_id").Value);

    /// <summary>Signs in a user without 2FA and returns the session.</summary>
    public async Task<LoginResult> SignInAsync(string login, string password = Password)
    {
        var outcome = await Login.Handle(new LoginRequest(login, password), TestContext.Current.CancellationToken);
        return outcome.Session ?? throw new InvalidOperationException("Expected a session, got a 2FA challenge.");
    }

    /// <summary>Turns 2FA on for the user and returns the secret, as their authenticator app would hold it.</summary>
    public async Task<byte[]> EnableTwoFactorAsync(User user)
    {
        var secret = Totp.GenerateSecret();
        user.BeginTwoFactorSetup(Protector.Protect(secret, user.Id));
        // As if confirmed in an earlier window, so the current code is still unused
        user.EnableTwoFactor(Clock.GetUtcNow().UtcDateTime, Totp.StepAt(Clock.GetUtcNow()) - 5);
        await Db.SaveChangesAsync();
        return secret;
    }

    /// <summary>Gives the user a fresh set of recovery codes and returns them.</summary>
    public async Task<IReadOnlyList<string>> AddRecoveryCodesAsync(User user)
    {
        var (codes, rows) = RecoveryCodes.CreateSet(user.Id, Clock.GetUtcNow().UtcDateTime);
        await new EfRecoveryCodeRepository(Db).ReplaceAllAsync(user.Id, rows);
        return codes;
    }

    /// <summary>The code an authenticator app would show right now.</summary>
    public string CurrentCode(byte[] secret, int stepOffset = 0) =>
        Totp.Compute(secret, Totp.StepAt(Clock.GetUtcNow()) + stepOffset);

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
