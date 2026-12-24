using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PermissionApp.Application.Common;
using PermissionApp.Application.Common.Outbox;
using PermissionApp.Infrastructure.Email;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Application.Features.Transactions;
using PermissionApp.Infrastructure.Transactions;
using PermissionApp.Application.Features.Branches;
using PermissionApp.Application.Features.LogLevelSettings;
using PermissionApp.Application.Features.Organisations;
using PermissionApp.Application.Features.Organisations.Places;
using PermissionApp.Application.Features.Permissions;
using PermissionApp.Application.Features.Products;
using PermissionApp.Application.Features.Roles;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Application.Features.Users;
using PermissionApp.Application.Features.Lending.Applications;
using PermissionApp.Infrastructure.Authentication;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.Infrastructure.Persistence.Interceptors;
using PermissionApp.Infrastructure.PlusGateway;
using PermissionApp.Infrastructure.Reports;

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
        services.AddScoped<IProductStore, EfProductStore>();
        services.AddScoped<IOrgPlaceStore, EfOrgPlaceStore>();
        services.AddScoped<ILoanStore, EfLoanStore>();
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

        services.AddScoped<EfOutbox>();
        services.AddScoped<IOutbox>(sp => sp.GetRequiredService<EfOutbox>());
        services.AddScoped<IOutboxStore>(sp => sp.GetRequiredService<EfOutbox>());
        services.AddEmail(configuration);

        // Sales, and online payments from the payment gateway when that's set up
        services.AddTransactionSources(configuration);

        // The Plus Gateway (loans). Off unless configured; a broken setup runs as Off.
        services.AddPlusGateway(configuration);

        return services;
    }
}
