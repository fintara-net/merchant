using PermissionApp.Application.Features.Organisations.Places;
using PermissionApp.Application.Features.Lending.Applications;
using PermissionApp.Application.Features.Lending.PaymentChecks;
using PermissionApp.Application.Features.Products;
using Microsoft.Extensions.DependencyInjection.Extensions;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PermissionApp.Application.Behaviors;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Branches;
using PermissionApp.Application.Features.Permissions;
using PermissionApp.Application.Features.Roles;
using PermissionApp.Application.Features.Organisations;
using PermissionApp.Application.Features.Transactions;
using PermissionApp.Application.Features.Users;
using PermissionApp.Application.Features.Users.Credentials;
using PermissionApp.Application.Common.Outbox;
using PermissionApp.Application.Logging;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(typeof(DependencyInjection).Assembly);
            cfg.AddOpenBehavior(typeof(LoggingBehavior<,>));
        });

        services.AddScoped<IValidator<CreatePermissionRequestDto>, CreatePermissionRequestValidator>();
        services.AddScoped<IValidator<CreateBranchRequestDto>, CreateBranchRequestValidator>();
        services.AddScoped<IValidator<UpdateBranchRequest>, UpdateBranchRequestValidator>();
        services.AddScoped<IValidator<CreateRoleRequestDto>, CreateRoleRequestValidator>();
        services.AddScoped<IValidator<UpdateRoleRequest>, UpdateRoleRequestValidator>();
        services.AddScoped<IValidator<LoginRequest>, LoginRequestValidator>();
        services.AddScoped<IValidator<ChangePasswordBody>, ChangePasswordBodyValidator>();

        services.AddScoped<IEffectivePermissionsResolver, EffectivePermissionsResolver>();
        services.AddScoped<AccountAccess>();
        services.AddScoped<SessionIssuer>();
        services.AddScoped<IValidator<TwoFactorLoginRequest>, TwoFactorLoginRequestValidator>();
        services.AddScoped<IValidator<ConfirmTwoFactorBody>, ConfirmTwoFactorBodyValidator>();
        services.AddScoped<IValidator<RegenerateRecoveryCodesBody>, RegenerateRecoveryCodesBodyValidator>();
        services.AddScoped<TwoFactorService>();
        services.AddSingleton<TwoFactorPolicy>();
        services.AddScoped<IStepUpCheck, StepUpCheck>();
        services.AddScoped<IValidator<VerifyTwoFactorBody>, VerifyTwoFactorBodyValidator>();

        // Dashboard features
        services.AddScoped<MerchantScope>();
        services.AddScoped<ProductService>();
        services.AddScoped<ProductCategoryService>();
        services.AddScoped<BrandService>();
        services.AddScoped<OrgScopeService>();
        services.AddScoped<OrgPlacesService>();
        services.AddScoped<ProductCatalogSeeder>();
        services.AddScoped<IValidator<ProductRequest>, ProductRequestValidator>();
        services.AddScoped<IValidator<CategoryRequest>, CategoryRequestValidator>();
        services.AddScoped<IValidator<BrandRequest>, BrandRequestValidator>();
        services.AddScoped<OrganisationService>();
        services.AddScoped<MerchantOnboardingService>();
        services.AddScoped<MerchantUploadSweeper>();
        services.AddScoped<DashboardUserService>();
        services.AddScoped<RoleManagementService>();
        services.AddScoped<IValidator<SaveRoleRequest>, SaveRoleRequestValidator>();
        services.AddScoped<TransactionService>();
        services.AddScoped<LoanApplicationService>();
        services.AddScoped<SaleMerchant>();
        services.AddScoped<IValidator<NewLoanApplicationRequest>, NewLoanApplicationValidator>();
        services.AddScoped<IValidator<VerifyOtpRequest>, VerifyOtpValidator>();
        services.AddScoped<IValidator<IssuingBankRequest>, IssuingBankRequestValidator>();
        services.AddScoped<IValidator<MerchantCompanyRequest>, MerchantCompanyRequestValidator>();
        services.AddScoped<IValidator<ShareholdersRequest>, ShareholdersRequestValidator>();
        services.AddScoped<IValidator<ContactsRequest>, ContactsRequestValidator>();
        services.AddScoped<IValidator<OutletsRequest>, OutletsRequestValidator>();
        services.AddScoped<IValidator<BusinessRequest>, BusinessRequestValidator>();
        services.AddScoped<IValidator<SettlementRequest>, SettlementRequestValidator>();
        services.AddScoped<IValidator<CreateDashboardUserRequest>, CreateDashboardUserRequestValidator>();
        services.AddScoped<IValidator<UpdateDashboardUserRequest>, UpdateDashboardUserRequestValidator>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddScoped<ISuperAdminGuard, SuperAdminGuard>();
        services.AddSingleton<ILoggerHelper, LoggerHelper>();

        services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

        services.Configure<JwtSettings>(configuration.GetSection("JwtSettings"));
        services.Configure<TwoFactorSettings>(configuration.GetSection(TwoFactorSettings.SectionName));
        services.Configure<VccSettings>(configuration.GetSection(VccSettings.SectionName));
        services.Configure<DemoAccountSettings>(configuration.GetSection(DemoAccountSettings.SectionName));
        services.AddSingleton<DemoAccounts>();

        // Work done after a change is saved (outbox), and the credentials email it sends
        services.Configure<OutboxSettings>(configuration.GetSection(OutboxSettings.SectionName));
        services.AddScoped<OutboxProcessor>();
        services.AddScoped<IOutboxHandler, CredentialsEmailHandler>();
        services.Configure<CredentialsEmailSettings>(configuration.GetSection(CredentialsEmailSettings.SectionName));
        services.AddScoped<CredentialsEmailAvailability>();

        // Books sales whose QR was paid, with nobody watching. One for the app: it remembers what it checked
        services.Configure<PaymentCheckSettings>(configuration.GetSection(PaymentCheckSettings.SectionName));
        services.AddSingleton<PaymentCheckProcessor>();

        services.AddScoped<DemoMerchantSeeder>();
        services.AddScoped<DemoOrganisationSeeder>();

        return services;
    }
}
