namespace PermissionApp.Infrastructure.Transactions;

/// <summary>
/// Which gateway merchant is which dashboard merchant. They have the same code, except where
/// FintaraGateway:MerchantIds says otherwise ("dashboard code": "gateway merchant ID").
///
/// A gateway ID belongs to one dashboard merchant at most. Once the settings give it to one, no other
/// merchant matches it, even one whose own code is the same text: they would see someone else's payments.
/// </summary>
public sealed class GatewayMerchantIds
{
    public const string Section = "FintaraGateway:MerchantIds";

    private readonly Dictionary<string, string?> _gatewayIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> _codes = new(StringComparer.Ordinal);

    public GatewayMerchantIds(IEnumerable<KeyValuePair<string, string?>> settings)
    {
        var problems = new List<string>();
        var entries = new List<(string Code, string GatewayId)>();
        foreach (var (key, value) in settings)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                problems.Add($"{Section}:{key} is empty and is ignored.");
                continue;
            }
            entries.Add((key.Trim(), value.Trim()));
        }

        foreach (var group in entries.GroupBy(e => e.GatewayId, StringComparer.Ordinal))
        {
            var shared = group.Count() > 1;
            if (shared)
            {
                problems.Add($"{Section} gives {string.Join(" and ", group.Select(e => e.Code))} the same gateway ID, so neither sees its payments.");
            }
            foreach (var (code, gatewayId) in group)
            {
                _gatewayIds[code] = shared ? null : gatewayId;
            }
            _codes[group.Key] = shared ? null : group.First().Code;
        }
        Problems = problems;
    }

    /// <summary>What's wrong with the settings; empty when they're fine.</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>The merchant's ID at the gateway, or null when no gateway payment is theirs.</summary>
    public string? GatewayIdOf(string merchantCode) =>
        _gatewayIds.TryGetValue(merchantCode, out var id) ? id
        : _codes.ContainsKey(merchantCode) ? null // given to another merchant
        : merchantCode;

    /// <summary>The dashboard code behind a gateway ID, or null when it belongs to no dashboard merchant.</summary>
    public string? CodeOf(string gatewayId) =>
        _codes.TryGetValue(gatewayId, out var code) ? code
        : _gatewayIds.ContainsKey(gatewayId) ? null // that merchant uses a different gateway ID
        : gatewayId;
}
