using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Persistence;

namespace PermissionApp.Tests.Authentication;

public sealed class DemoMerchantSeederTests : IDisposable
{
    private const string DemoPassword = "demo-password-123";
    private readonly AuthHarness _h = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public DemoMerchantSeederTests()
    {
        _h.Db.Roles.Add(new Role(null, "Merchant Admin", DashboardRoles.Merchant, null, isSystemRole: true, isActive: true));
        _h.Db.SaveChanges();
    }

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task Creates_the_merchant_and_its_admin_once()
    {
        Assert.Equal(DemoSeedOutcome.Created, await Seeder(Enabled()).SeedAsync(Ct));
        Assert.Equal(DemoSeedOutcome.AlreadyThere, await Seeder(Enabled()).SeedAsync(Ct));

        var merchant = await _h.Db.Tenants.SingleAsync(t => t.Code == "MER00217", Ct);
        Assert.Equal("Kingsway Mobiles", merchant.Name);
        Assert.Equal("9801234567", merchant.PhoneNumber);
        Assert.Equal(TenantType.Merchant, merchant.Type);
        Assert.Equal(TenantStatus.Active, merchant.Status);

        var user = await _h.Db.Users.SingleAsync(u => u.Username == "demo-merchant", Ct);
        Assert.Equal(UserType.Merchant, user.Type);
        Assert.Equal(("Kingsway", "Mobiles"), (user.FirstName, user.LastName));
        Assert.Equal(merchant.Id, user.OrganisationId);
        Assert.False(user.MustChangePassword);
        var role = await _h.Db.Roles.SingleAsync(r => r.Code == DashboardRoles.Merchant, Ct);
        Assert.True(await _h.Db.UserRoles.AnyAsync(r => r.UserId == user.Id && r.RoleId == role.Id && r.TenantId == merchant.Id, Ct));
        Assert.True(await _h.Db.UserTenants.AnyAsync(t => t.UserId == user.Id && t.TenantId == merchant.Id, Ct));
        Assert.Equal(1, await _h.Db.Users.CountAsync(Ct));
    }

    [Fact]
    public async Task An_existing_demo_store_is_renamed_and_keeps_its_user()
    {
        var old = Enabled();
        old.Merchant.Name = "Demo Store";
        old.Merchant.Code = "DEMO-STORE";
        old.Merchant.Phone = "9800000000";
        await Seeder(old).SeedAsync(Ct);
        var before = await _h.Db.Users.AsNoTracking().SingleAsync(Ct);

        await Seeder(Enabled()).SeedAsync(Ct);

        var merchant = await _h.Db.Tenants.SingleAsync(Ct);
        Assert.Equal(("Kingsway Mobiles", "MER00217", "9801234567"), (merchant.Name, merchant.Code, merchant.PhoneNumber));
        var after = await _h.Db.Users.AsNoTracking().SingleAsync(Ct);
        Assert.Equal((before.Id, before.PasswordHash, merchant.Id), (after.Id, after.PasswordHash, after.OrganisationId));
        // Shown in the top bar by the merchant's name, not "Demo Merchant"
        Assert.Equal(("Kingsway", "Mobiles"), (after.FirstName, after.LastName));
    }

    [Fact]
    public void Only_the_demo_merchant_has_an_address()
    {
        var demo = new DemoAccounts(Options.Create(Enabled()));
        Assert.Equal("Durbar Marg (Kingsway), Kathmandu", demo.AddressFor("mer00217"));
        Assert.Null(demo.AddressFor("MER00001"));
    }

    [Fact]
    public async Task A_code_already_used_by_a_real_merchant_is_left_alone()
    {
        _h.Db.Tenants.Add(Tenant.CreateMerchant("Real Shop", "MER00217", "123456789", "9811111111", "shop@example.com"));
        await _h.Db.SaveChangesAsync(Ct);

        Assert.Equal(DemoSeedOutcome.AlreadyThere, await Seeder(Enabled()).SeedAsync(Ct));

        Assert.Equal("Real Shop", (await _h.Db.Tenants.SingleAsync(Ct)).Name);
        Assert.False(await _h.Db.Users.AnyAsync(Ct));
    }

    [Fact]
    public async Task Without_a_password_nothing_is_created()
    {
        Assert.Equal(DemoSeedOutcome.Skipped, await Seeder(new DemoAccountSettings()).SeedAsync(Ct));

        Assert.False(await _h.Db.Tenants.AnyAsync(Ct));
        Assert.False(await _h.Db.Users.AnyAsync(Ct));
    }

    [Fact]
    public async Task An_existing_demo_user_keeps_its_password()
    {
        await Seeder(Enabled()).SeedAsync(Ct);
        var before = (await _h.Db.Users.AsNoTracking().SingleAsync(Ct)).PasswordHash;

        var changed = Enabled();
        changed.Merchant.Password = "another-password-456";
        await Seeder(changed).SeedAsync(Ct);

        Assert.Equal(before, (await _h.Db.Users.AsNoTracking().SingleAsync(Ct)).PasswordHash);
    }

    [Fact]
    public async Task The_demo_user_signs_in_without_two_factor()
    {
        await Seeder(Enabled()).SeedAsync(Ct);
        var demo = new DemoAccounts(Options.Create(Enabled()));
        var user = await _h.Db.Users.SingleAsync(Ct);

        Assert.True(demo.IsDemo(user));
        Assert.False(demo.RequiresTwoFactor(user));
        Assert.Equal(PasswordVerificationResult.Success,
            new PasswordHasher<User>().VerifyHashedPassword(user, user.PasswordHash, DemoPassword));
    }

    [Fact]
    public async Task A_short_password_is_refused()
    {
        var settings = Enabled();
        settings.Merchant.Password = "short";

        await Assert.ThrowsAsync<InvalidOperationException>(() => Seeder(settings).SeedAsync(Ct));
    }

    private static DemoAccountSettings Enabled() => new() { Merchant = new DemoMerchantSettings { Password = DemoPassword } };

    private DemoMerchantSeeder Seeder(DemoAccountSettings settings) => new(
        Options.Create(settings),
        new EfTenantRepository(_h.Db),
        new EfUserRepository(_h.Db),
        new EfUserTenantRepository(_h.Db),
        new EfUserRoleRepository(_h.Db),
        new EfRoleRepository(_h.Db),
        new PasswordHasher<User>(),
        new EfTransactionRunner(_h.Db),
        NullLogger<DemoMerchantSeeder>.Instance);
}
