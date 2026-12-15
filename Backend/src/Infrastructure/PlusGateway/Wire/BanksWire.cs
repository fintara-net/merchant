using PermissionApp.Application.Features.Lending.Gateway;

namespace PermissionApp.Infrastructure.PlusGateway.Wire;

/// <summary>GET api/v1/banks</summary>
internal static class BanksWire
{
    public const string Path = "api/v1/banks";

    internal sealed record Data(IReadOnlyList<Bank>? Banks);

    internal sealed record Bank(string? BankId, string? BankCode, string? BankName, bool IsActive);

    /// <summary>The active banks, each with an id, code and name.</summary>
    public static IReadOnlyList<GatewayBank> ToBanks(Data? data) =>
        (data?.Banks ?? [])
            .Where(b => b.IsActive && !string.IsNullOrWhiteSpace(b.BankId)
                && !string.IsNullOrWhiteSpace(b.BankCode) && !string.IsNullOrWhiteSpace(b.BankName))
            .Select(b => new GatewayBank(b.BankId!.Trim(), b.BankCode!.Trim(), b.BankName!.Trim()))
            .ToList();
}
