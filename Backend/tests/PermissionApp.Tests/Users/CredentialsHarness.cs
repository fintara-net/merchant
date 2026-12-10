using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Common.Outbox;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Organisations;
using PermissionApp.Application.Features.Organisations.Places;
using PermissionApp.Application.Features.Users;
using PermissionApp.Application.Features.Users.Credentials;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Authentication;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.Users;

/// <summary>
/// User Management with credential emails, end to end in memory: the real user service, outbox,
/// credentials handler and sign-in over SQLite, with a fake email server and a capturing logger.
/// </summary>
public sealed class CredentialsHarness : IDisposable
{
    public const string LoginUrl = "https://lending.example.test/login";

    private readonly SqliteConnection _connection;
    private readonly PasswordHasher<User> _hasher = new();

    public AppDbContext Db { get; }
    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
    public FakeEmailSender Email { get; } = new();
    public CapturingLoggerProvider Logs { get; } = new();
    public OutboxSettings OutboxSettings { get; } = new() { MaxAttempts = 5, BackoffSeconds = [60] };
    public DashboardUserService Users { get; }
    public LoginHandler Login { get; }
    public User SuperAdmin { get; }
    public Tenant Merchant { get; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public CredentialsHarness()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        Db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        Db.Database.EnsureCreated();

        Users = NewUserService(Db);

        var jwt = Options.Create(new JwtSettings
        {
            SecretKey = new string('k', 64), Issuer = "tests", Audience = "tests",
            AccessTokenExpirationMinutes = 15, RefreshTokenExpirationDays = 7
        });
        var tokens = new JwtTokenGenerator(jwt);
        var policy = new TwoFactorPolicy(Options.Create(new TwoFactorSettings()), new DemoAccounts(Options.Create(new DemoAccountSettings())));
        var userTenants = new EfUserTenantRepository(Db);
        Login = new LoginHandler(new EfUserRepository(Db), userTenants, Resolver(Db),
            new SessionIssuer(new EfRefreshTokenRepository(Db), tokens, jwt), _hasher, tokens,
            new AccountAccess(new EfTenantRepository(Db), userTenants), policy, Clock);

        var catalogue = PermissionCatalogue.Areas
            .ToDictionary(a => a.Code, a => new Permission(a.Code, a.Name, a.Name, null, isSystemPermission: true, isActive: true));
        Db.Permissions.AddRange(catalogue.Values);
        foreach (var definition in DashboardRoles.MerchantRoles)
        {
            var role = new Role(null, definition.Name, definition.Code, definition.Description, isSystemRole: true, isActive: true);
            Db.Roles.Add(role);
            foreach (var (resource, actions) in definition.Grants)
            {
                Db.RolePermissions.Add(new RolePermission(role.Id, catalogue[resource].Id, actions));
            }
        }
        Merchant = Tenant.CreateMerchant("Himal Traders", "MER001", "123456789", "9800000000", "owner@himal.test");
        Db.Tenants.Add(Merchant);
        SuperAdmin = new User("root", "root@fintara.test", "hash", "Root", "Admin", "9800000001", UserType.SuperAdmin, null);
        Db.Users.Add(SuperAdmin);
        Db.SaveChanges();
    }

    private IEffectivePermissionsResolver Resolver(AppDbContext db) =>
        new EffectivePermissionsResolver(new EfUserRoleRepository(db), new EfRolePermissionRepository(db),
            new EfPermissionRepository(db), new EfRoleRepository(db), new EfUserRepository(db));

    private DashboardUserService NewUserService(AppDbContext db)
    {
        var roles = new EfRoleRepository(db);
        var userRoles = new EfUserRoleRepository(db);
        return new DashboardUserService(
            new EfUserRepository(db), new EfTenantRepository(db), new EfUserTenantRepository(db), userRoles, roles,
            new EfRefreshTokenRepository(db), new EfRecoveryCodeRepository(db), new SuperAdminGuard(roles, userRoles),
            Resolver(db), new EfRolePermissionRepository(db), new EfPermissionRepository(db), _hasher,
            new EfTransactionRunner(db), new EfAuditLog(db), Clock, new MerchantScope(new EfTenantRepository(db)),
            new OrgScopeService(new EfOrgPlaceStore(db)), new EfOutbox(db, Clock), Availability);
    }

    public CredentialsEmailAvailability Availability =>
        new(Email, Options.Create(new CredentialsEmailSettings { LoginUrl = LoginUrl }));

    /// <summary>A new merchant user, created by the super admin</summary>
    public Task<CreatedDashboardUserResponse> CreateAsync(bool emailCredentials, string username = "new.user") =>
        Users.CreateAsync(SuperAdmin.Id, new CreateDashboardUserRequest(
            username, "New", null, "User", "9800000002", $"{username}@example.com", StatusValues.Active,
            UserTypeNames.Merchant, BankId: null, MerchantId: Merchant.Id, RoleCode: DashboardRoles.MerchantViewer,
            EmailCredentials: emailCredentials), Ct);

    /// <summary>One pass of the outbox worker, in its own scope like the real one</summary>
    public async Task<int> RunWorkerAsync()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        var factory = Logs.Factory();
        var handler = new CredentialsEmailHandler(new EfUserRepository(db), new EfRefreshTokenRepository(db), _hasher,
            new EfTransactionRunner(db), new EfAuditLog(db), Email,
            Options.Create(new CredentialsEmailSettings { LoginUrl = LoginUrl }), Clock,
            factory.CreateLogger<CredentialsEmailHandler>());
        var processor = new OutboxProcessor(new EfOutbox(db, Clock), [handler], Clock, Options.Create(OutboxSettings),
            factory.CreateLogger<OutboxProcessor>());
        var worked = await processor.RunOnceAsync(Ct);
        // What happens next is a new request with its own context, which sees the worker's changes
        Db.ChangeTracker.Clear();
        return worked;
    }

    /// <summary>Runs the worker until nothing is left to do, moving the clock past each backoff</summary>
    public async Task DrainOutboxAsync()
    {
        for (var pass = 0; pass < 20; pass++)
        {
            await RunWorkerAsync();
            if (!await Db.OutboxMessages.AsNoTracking().AnyAsync(m => m.Status == OutboxStatus.Pending, Ct)) return;
            Clock.Advance(TimeSpan.FromHours(1));
        }
        throw new InvalidOperationException("The outbox never emptied.");
    }

    /// <summary>The temporary password in an email</summary>
    public static string PasswordIn(Application.Common.Email.EmailMessage email) =>
        Regex.Match(email.TextBody, @"Temporary password: (\S+)").Groups[1].Value is { Length: > 0 } password
            ? password
            : throw new InvalidOperationException("The email has no temporary password.");

    /// <summary>The user as User Management lists them</summary>
    public async Task<DashboardUserResponse> ListedAsync(Guid id) =>
        (await Users.ListAsync(SuperAdmin.Id, null, null, 1, 100, Ct)).Items.Single(u => u.Id == id);

    public async Task<User> ReloadAsync(Guid id)
    {
        Db.ChangeTracker.Clear();
        return await Db.Users.SingleAsync(u => u.Id == id, Ct);
    }

    /// <summary>Every value in every table, as text: for checking a secret is stored nowhere</summary>
    public async Task<string> WholeDatabaseAsTextAsync()
    {
        var text = new System.Text.StringBuilder();
        var tables = new List<string>();
        await using (var list = _connection.CreateCommand())
        {
            list.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table'";
            await using var reader = await list.ExecuteReaderAsync(Ct);
            while (await reader.ReadAsync(Ct)) tables.Add(reader.GetString(0));
        }
        foreach (var table in tables)
        {
            await using var select = _connection.CreateCommand();
            select.CommandText = $"SELECT * FROM \"{table}\"";
            await using var reader = await select.ExecuteReaderAsync(Ct);
            while (await reader.ReadAsync(Ct))
            {
                for (var i = 0; i < reader.FieldCount; i++) text.Append(reader.GetValue(i)).Append('|');
                text.AppendLine();
            }
        }
        return text.ToString();
    }

    public void Dispose()
    {
        Db.Dispose();
        _connection.Dispose();
    }
}
