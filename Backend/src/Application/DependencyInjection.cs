using Microsoft.Extensions.DependencyInjection.Extensions;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PermissionApp.Application.Behaviors;
using PermissionApp.Application.Features.Auth;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Branches;
using PermissionApp.Application.Features.Permissions;
using PermissionApp.Application.Features.Roles;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Application.Features.Users;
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

        services.AddScoped<IValidator<CreateTenantRequestDto>, CreateTenantRequestValidator>();
        services.AddScoped<IValidator<UpdateTenantRequest>, UpdateTenantRequestValidator>();
        services.AddScoped<IValidator<CreatePermissionRequestDto>, CreatePermissionRequestValidator>();
        services.AddScoped<IValidator<CreateBranchRequestDto>, CreateBranchRequestValidator>();
        services.AddScoped<IValidator<UpdateBranchRequest>, UpdateBranchRequestValidator>();
        services.AddScoped<IValidator<CreateRoleRequestDto>, CreateRoleRequestValidator>();
        services.AddScoped<IValidator<UpdateRoleRequest>, UpdateRoleRequestValidator>();
        services.AddScoped<IValidator<CreateUserRequestDto>, CreateUserRequestValidator>();
        services.AddScoped<IValidator<UpdateUserRequest>, UpdateUserRequestValidator>();
        services.AddScoped<IValidator<LoginRequest>, LoginRequestValidator>();

        services.AddScoped<IEffectivePermissionsResolver, EffectivePermissionsResolver>();
        services.AddScoped<AccountAccess>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddScoped<ISuperAdminGuard, SuperAdminGuard>();
        services.AddSingleton<ILoggerHelper, LoggerHelper>();

        services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

        services.Configure<JwtSettings>(configuration.GetSection("JwtSettings"));

        return services;
    }
}
