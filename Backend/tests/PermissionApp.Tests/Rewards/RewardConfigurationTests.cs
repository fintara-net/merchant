using Microsoft.Extensions.Configuration;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Me;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Rewards;

namespace PermissionApp.Tests.Rewards;

public sealed class RewardConfigurationTests
{
    private static ConfigurationRewardSecretStore Store(params (string Key, string Value)[] values) =>
        new(new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
            .Build());

    [Fact]
    public void Reads_a_secret_by_its_reference()
    {
        var store = Store(("RewardEngine:Secrets:bank-a-2026", "secret-a"));

        Assert.Equal("secret-a", store.GetSecret("bank-a-2026"));
        Assert.Null(store.GetSecret("bank-b-2026"));
    }

    [Fact]
    public void A_reference_cannot_read_another_setting()
    {
        var store = Store(("JwtSettings:SecretKey", "jwt-key"), ("RewardEngine:Secrets:x", "s"));

        // ':' would walk the configuration tree; it's refused before any lookup
        Assert.Null(store.GetSecret("x:..:..:JwtSettings:SecretKey"));
        Assert.Null(store.GetSecret("../JwtSettings"));
    }

    [Fact]
    public void Bank_users_can_issue_and_see_rewards()
    {
        Assert.Equal(PermissionAction.Read | PermissionAction.Create, DashboardRoles.OrganisationGrants[DashboardResources.Rewards]);
        Assert.Equal(
            [DashboardPermissions.RewardsRead, DashboardPermissions.RewardsCreate],
            DashboardPermissions.FromGrants(DashboardRoles.OrganisationGrants).Where(p => p.StartsWith("rewards:")));
    }

    [Fact]
    public void No_merchant_role_can_hold_rewards()
    {
        Assert.All(DashboardRoles.MerchantRoles, role => Assert.False(role.Grants.ContainsKey(DashboardResources.Rewards)));
        Assert.False(PermissionCatalogue.Areas.Single(a => a.Code == DashboardResources.Rewards).AllowedForMerchants);
    }
}
