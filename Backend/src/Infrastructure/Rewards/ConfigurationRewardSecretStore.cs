using Microsoft.Extensions.Configuration;
using PermissionApp.Application.Features.Rewards;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Rewards;

/// <summary>
/// Engine secrets from protected deployment configuration: <c>RewardEngine:Secrets:&lt;reference&gt;</c>,
/// normally set as the environment variable <c>RewardEngine__Secrets__&lt;reference&gt;</c> or by a
/// secret manager that feeds configuration (Key Vault, AWS Secrets Manager, Vault agent). Never
/// put a value in appsettings*.json or in the database. Read on every call: a reloadable source
/// (e.g. a secret manager provider) takes effect at once; environment variables need a restart.
/// </summary>
public sealed class ConfigurationRewardSecretStore(IConfiguration configuration) : IRewardSecretStore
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
