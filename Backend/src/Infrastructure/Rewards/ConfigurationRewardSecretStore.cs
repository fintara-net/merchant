using Microsoft.Extensions.Configuration;
using PermissionApp.Application.Features.Rewards;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Rewards;

/// <summary>
/// Legacy, read-only: engine secrets named in server configuration
/// (<c>RewardEngine:Secrets:&lt;reference&gt;</c>, e.g. the environment variable
/// <c>RewardEngine__Secrets__&lt;reference&gt;</c> or .NET user secrets locally). Only integrations set
/// up before secrets could be saved from the dashboard use it; new banks never need it. Replacing
/// such a bank's secret in the dashboard moves it to the encrypted store.
/// </summary>
public sealed class ConfigurationRewardSecretStore(IConfiguration configuration)
{
    public const string Section = "RewardEngine:Secrets";

    public string? GetSecret(string reference)
    {
        // Same rule as when it was saved: no ':' or '.', so it can't name another setting
        if (!RewardIntegration.IsValidSecretReference(reference))
        {
            return null;
        }

        var value = configuration[$"{Section}:{reference}"];
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
