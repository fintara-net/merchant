using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Application.Features.Transactions;
using PermissionApp.Infrastructure.Transactions;
using PermissionApp.Application.Features.Branches;
using PermissionApp.Application.Features.LogLevelSettings;
using PermissionApp.Application.Features.Organisations;
using PermissionApp.Application.Features.Permissions;
using PermissionApp.Application.Features.Roles;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Application.Features.Users;
using PermissionApp.Application.Features.Lending;
using PermissionApp.Application.Features.Rewards;
using PermissionApp.Infrastructure.Authentication;
using PermissionApp.Infrastructure.Lending;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.Infrastructure.Persistence.Interceptors;
using PermissionApp.Infrastructure.Reports;
using PermissionApp.Infrastructure.Rewards;

namespace PermissionApp.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<AuditableEntitySaveChangesInterceptor>();

        services.AddDbContext<AppDbContext>((sp, options) =>
            options.UseNpgsql(configuration.GetConnectionString("DefaultConnection"))
                .AddInterceptors(sp.GetRequiredService<AuditableEntitySaveChangesInterceptor>()));

        services.AddScoped<ITenantRepository, EfTenantRepository>();
        services.AddScoped<IMerchantOnboardingStore, EfMerchantOnboardingStore>();
        services.AddScoped<ITerminalDirectory, EfTerminalDirectory>();
        services.AddSingleton<ISpreadsheetWriter, ClosedXmlSpreadsheetWriter>();
        services.AddScoped<IPermissionRepository, EfPermissionRepository>();
        services.AddScoped<IBranchRepository, EfBranchRepository>();
        services.AddScoped<IRoleRepository, EfRoleRepository>();
        services.AddScoped<IRolePermissionRepository, EfRolePermissionRepository>();
        services.AddScoped<IUserRepository, EfUserRepository>();
        services.AddScoped<IUserRoleRepository, EfUserRoleRepository>();
        services.AddScoped<IUserBranchRepository, EfUserBranchRepository>();
        services.AddScoped<IUserTenantRepository, EfUserTenantRepository>();
        services.AddScoped<IRefreshTokenRepository, EfRefreshTokenRepository>();
        services.AddScoped<ILogLevelSettingsRepository, EfLogLevelSettingsRepository>();

        services.AddScoped<IJwtTokenGenerator, JwtTokenGenerator>();
        services.AddScoped<IRecoveryCodeRepository, EfRecoveryCodeRepository>();
        services.AddSingleton<ISecretProtector, AesGcmSecretProtector>();

        services.AddScoped<ITransactionRunner, EfTransactionRunner>();
        services.AddScoped<IAuditLog, EfAuditLog>();

        // Transactions are read from the txn schema with a separate read-only login and raw SQL,
        // never through EF Core. Without the setting, the list stays empty.
        var transactionsConnection = configuration.GetConnectionString("TransactionsReadOnly");
        if (string.IsNullOrWhiteSpace(transactionsConnection))
        {
            services.AddScoped<ITransactionSource, NotConfiguredTransactionSource>();
        }
        else
        {
            services.AddSingleton(_ => new TransactionsDatabase(NpgsqlDataSource.Create(transactionsConnection)));
            services.AddScoped<ITransactionSource, PostgresTransactionSource>();
        }

        // The lending system (LOS). Without Los:BaseUrl the lending endpoints answer 502.
        var los = configuration.GetSection(LosOptions.Section).Get<LosOptions>() ?? new LosOptions();
        services.AddHttpClient<ILosClient, LosClient>(client =>
        {
            if (Uri.TryCreate(los.BaseUrl.TrimEnd('/') + "/", UriKind.Absolute, out var baseUri))
            {
                client.BaseAddress = baseUri;
            }
            client.Timeout = TimeSpan.FromSeconds(los.TimeoutSeconds);
            client.DefaultRequestHeaders.Accept.Add(new("application/json"));
        });

        // Rewards through the redemption engine. Each bank's HMAC secret is saved from the
        // dashboard into the encrypted secret store (key from RewardEngine:SecretEncryptionKey,
        // never in the database). Legacy integrations may still name a configuration setting.
        services.AddScoped<IRewardStore, EfRewardStore>();
        var secretEncryption = configuration.GetSection(RewardEngineOptions.Section).Get<RewardSecretEncryptionOptions>()
            ?? new RewardSecretEncryptionOptions();
        services.AddSingleton(_ => new RewardSecretCipher(secretEncryption));
        services.AddSingleton<ConfigurationRewardSecretStore>();
        services.AddScoped<EncryptedRewardSecretStore>();
        services.AddScoped<IRewardSecretStore, RewardSecretStore>();
        var rewardEngine = configuration.GetSection(RewardEngineOptions.Section).Get<RewardEngineOptions>() ?? new RewardEngineOptions();
        services.AddHttpClient<IRewardEngineClient, RewardEngineClient>(client =>
        {
            if (Uri.TryCreate(rewardEngine.BaseUrl.TrimEnd('/') + "/", UriKind.Absolute, out var baseUri))
            {
                client.BaseAddress = baseUri;
            }
            client.Timeout = TimeSpan.FromSeconds(rewardEngine.TimeoutSeconds);
            client.DefaultRequestHeaders.Accept.Add(new("application/json"));
        });

        return services;
    }
}
