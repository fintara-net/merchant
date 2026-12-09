using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Organisations.Places;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Persistence;

namespace PermissionApp.Tests.Authentication;

/// <summary>The demo merchant's branches, outlets and the users who show what each level sees.</summary>
public sealed class DemoOrganisationSeederTests : IDisposable
{
    private const string DemoPassword = "demo-password-123";
    private readonly AuthHarness _h = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public DemoOrganisationSeederTests()
    {
        foreach (var definition in DashboardRoles.MerchantRoles)
        {
            var role = new Role(null, definition.Name, definition.Code, null, isSystemRole: true, isActive: true);
            _h.Db.Roles.Add(role);
        }
        _h.Db.SaveChanges();
    }

    public void Dispose() => _h.Dispose();

    private static DemoAccountSettings Settings(bool enabled = true) =>
        new() { Merchant = new DemoMerchantSettings { Password = enabled ? DemoPassword : "" } };

    private async Task SeedAsync(DemoAccountSettings settings)
    {
        var options = Options.Create(settings);
        await new DemoMerchantSeeder(options, new EfTenantRepository(_h.Db), new EfUserRepository(_h.Db),
            new EfUserTenantRepository(_h.Db), new EfUserRoleRepository(_h.Db), new EfRoleRepository(_h.Db),
            new PasswordHasher<User>(), new EfTransactionRunner(_h.Db), NullLogger<DemoMerchantSeeder>.Instance).SeedAsync(Ct);
        await new DemoOrganisationSeeder(options, new EfUserRepository(_h.Db), new EfUserTenantRepository(_h.Db),
            new EfUserRoleRepository(_h.Db), new EfRoleRepository(_h.Db), new EfMerchantOnboardingStore(_h.Db),
            new EfOrgPlaceStore(_h.Db), new PasswordHasher<User>(), new EfTransactionRunner(_h.Db),
            NullLogger<DemoOrganisationSeeder>.Instance).SeedAsync(Ct);
    }

    [Fact]
    public async Task The_demo_merchant_gets_branches_outlets_and_scoped_users()
    {
        await SeedAsync(Settings());
        await SeedAsync(Settings()); // a rerun adds nothing

        var merchant = await _h.Db.Tenants.SingleAsync(Ct);
        var places = await _h.Db.Branches.Where(b => b.TenantId == merchant.Id).ToListAsync(Ct);
        string Path(Branch b) => b.ParentBranchId is { } p ? $"{places.Single(x => x.Id == p).Name}/{b.Name}" : b.Name;
        Assert.Equal(["Branch A", "Branch A/Outlet A1", "Branch A/Outlet A2", "Branch B", "Branch B/Outlet B1", "Branch B/Outlet B2"],
            places.Select(Path).Order());
        Assert.Equal(4, await _h.Db.Terminals.CountAsync(Ct));

        async Task<(string Role, string? Place)> Of(string username)
        {
            var user = await _h.Db.Users.SingleAsync(u => u.Username == username, Ct);
            var role = await (from ur in _h.Db.UserRoles join r in _h.Db.Roles on ur.RoleId equals r.Id
                              where ur.UserId == user.Id && ur.TenantId == merchant.Id select r.Code).SingleAsync(Ct);
            var place = await _h.Db.UserBranches.Where(ub => ub.UserId == user.Id && ub.IsActive).Select(ub => ub.BranchId).ToListAsync(Ct);
            Assert.Equal(merchant.Id, user.OrganisationId);
            Assert.True(new PasswordHasher<User>().VerifyHashedPassword(user, user.PasswordHash, DemoPassword) != PasswordVerificationResult.Failed);
            return (role, place.Count == 0 ? null : Path(places.Single(p => p.Id == place.Single())));
        }

        Assert.Equal((DashboardRoles.Merchant, (string?)null), await Of("demo-merchant"));
        Assert.Equal((DashboardRoles.MerchantManager, "Branch A"), await Of("demo-branch-manager"));
        Assert.Equal((DashboardRoles.MerchantManager, "Branch A/Outlet A1"), await Of("demo-outlet-manager"));
        Assert.Equal((DashboardRoles.MerchantViewer, (string?)null), await Of("demo-viewer"));
        Assert.Equal(4, await _h.Db.Users.CountAsync(Ct));

        // All four sign in without two-factor, like the demo merchant
        var demo = new DemoAccounts(Options.Create(Settings()));
        Assert.All(await _h.Db.Users.ToListAsync(Ct), u => Assert.True(demo.IsDemo(u)));
    }

    [Fact]
    public async Task Nothing_is_added_when_demo_is_off()
    {
        await SeedAsync(Settings(enabled: false));

        Assert.Equal(0, await _h.Db.Branches.CountAsync(Ct));
        Assert.Equal(0, await _h.Db.Users.CountAsync(Ct));
        Assert.Empty(new DemoAccounts(Options.Create(Settings(enabled: false))).Usernames);
    }

    [Fact]
    public async Task A_demo_merchant_that_already_has_places_keeps_them()
    {
        await SeedAsync(Settings());
        var merchant = await _h.Db.Tenants.SingleAsync(Ct);
        var a2 = await _h.Db.Branches.SingleAsync(b => b.Name == "Outlet A2", Ct);
        a2.UpdateOnboardingDetails(a2.Position, "Durbar Marg", "9800000099");
        await _h.Db.SaveChangesAsync(Ct);

        await SeedAsync(Settings());

        Assert.True(await _h.Db.Branches.AnyAsync(b => b.Name == "Durbar Marg" && b.TenantId == merchant.Id, Ct));
        Assert.Equal(6, await _h.Db.Branches.CountAsync(Ct));
    }
}
