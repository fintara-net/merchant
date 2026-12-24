using PermissionApp.Infrastructure.Transactions;

namespace PermissionApp.Tests.Transactions;

public sealed class GatewayMerchantIdsTests
{
    private static GatewayMerchantIds Ids(params (string Code, string? GatewayId)[] settings) =>
        new(settings.Select(s => KeyValuePair.Create(s.Code, s.GatewayId)));

    [Fact]
    public void Without_settings_the_gateway_id_is_the_merchant_code()
    {
        var ids = Ids();

        Assert.Equal("MER-001", ids.GatewayIdOf("MER-001"));
        Assert.Equal("MER-001", ids.CodeOf("MER-001"));
        Assert.Empty(ids.Problems);
    }

    [Fact]
    public void A_merchant_in_the_settings_uses_only_the_id_given_there()
    {
        var ids = Ids(("MER-001", "himal-live"));

        Assert.Equal("himal-live", ids.GatewayIdOf("MER-001"));
        Assert.Equal("MER-001", ids.CodeOf("himal-live"));
        // Payments under the plain code are some other shop's, not this merchant's
        Assert.Null(ids.CodeOf("MER-001"));
    }

    [Fact]
    public void An_id_given_to_one_merchant_never_matches_another_with_that_code()
    {
        var ids = Ids(("MER-001", "MER-002"));

        Assert.Null(ids.GatewayIdOf("MER-002"));
        Assert.Equal("MER-001", ids.CodeOf("MER-002"));
    }

    [Fact]
    public void Two_merchants_can_swap_ids()
    {
        var ids = Ids(("MER-001", "MER-002"), ("MER-002", "MER-001"));

        Assert.Equal("MER-002", ids.GatewayIdOf("MER-001"));
        Assert.Equal("MER-001", ids.GatewayIdOf("MER-002"));
        Assert.Equal("MER-002", ids.CodeOf("MER-001"));
        Assert.Empty(ids.Problems);
    }

    [Fact]
    public void An_id_given_to_two_merchants_goes_to_neither_and_is_reported()
    {
        var ids = Ids(("MER-001", "shared"), ("MER-002", "shared"));

        Assert.Null(ids.GatewayIdOf("MER-001"));
        Assert.Null(ids.GatewayIdOf("MER-002"));
        Assert.Null(ids.CodeOf("shared"));
        Assert.Contains("MER-001 and MER-002", Assert.Single(ids.Problems));
    }

    [Fact]
    public void Ids_match_exactly_and_empty_settings_are_ignored()
    {
        var ids = Ids(("MER-001", " "), ("MER-002", "Himal"));

        Assert.Equal("MER-001", ids.GatewayIdOf("MER-001"));
        Assert.Contains("MER-001", Assert.Single(ids.Problems));
        Assert.Equal("himal", ids.CodeOf("himal"));
        Assert.Equal("mer-002", ids.GatewayIdOf("mer-002"));
    }
}
