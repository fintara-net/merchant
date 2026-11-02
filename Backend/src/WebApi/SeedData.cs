using Microsoft.AspNetCore.Identity;
using PermissionApp.Application.Features.LogLevelSettings;
using PermissionApp.Application.Features.Menus;
using PermissionApp.Application.Features.Permissions;
using PermissionApp.Application.Features.Roles;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Logging;

namespace PermissionApp.WebApi;

public static class SeedData
{
    // One Permission row per resource now (not per resource+action) - the action bits live on
    // RolePermission.AllowedActions instead.
    private static readonly (string Resource, string Module)[] Resources =
    {
        ("tenant", "Tenant Management"),
        ("branch", "Branch Management"),
        ("user", "User Management"),
        ("role", "Role Management"),
        ("permission", "Permission Management")
    };

    public static async Task SeedSuperAdminAsync(IServiceProvider services)
    {
        var roleRepository = services.GetRequiredService<IRoleRepository>();
        var userRepository = services.GetRequiredService<IUserRepository>();

        // Roles and the admin account are checked separately, so a first run that stopped
        // halfway (for example, before the password was configured) finishes on the next run.
        var existingSystemRoles = await roleRepository.GetByTenantIdAsync(null);
        var superAdminRole = existingSystemRoles.FirstOrDefault(r => r.Code == "super-admin")
            ?? await SeedSuperAdminRoleAsync(services);

        // Only ever seed into an empty user table: there is exactly one super admin.
        if ((await userRepository.GetAllAsync()).Count > 0)
        {
            return;
        }

        await SeedSuperAdminUserAsync(services, superAdminRole);
    }

    private static async Task<Role> SeedSuperAdminRoleAsync(IServiceProvider services)
    {
        var roleRepository = services.GetRequiredService<IRoleRepository>();
        var permissionRepository = services.GetRequiredService<IPermissionRepository>();
        var rolePermissionRepository = services.GetRequiredService<IRolePermissionRepository>();

        var permissions = new List<Permission>();
        foreach (var (resource, module) in Resources)
        {
            var permission = new Permission(
                resource,
                module,
                module,
                description: null,
                isSystemPermission: true,
                isActive: true);

            await permissionRepository.AddAsync(permission);
            permissions.Add(permission);
        }

        var superAdminRole = new Role(
            tenantId: null,
            name: "Super Admin",
            code: "super-admin",
            description: "Platform-level administrator with no tenant boundary.",
            isSystemRole: true,
            isActive: true);
        await roleRepository.AddAsync(superAdminRole);

        // All = -1 (every bit, including any action added in the future), not just the
        // Create|Read|Update|Delete known today - see PermissionAction for why.
        foreach (var permission in permissions)
        {
            var rolePermission = new RolePermission(superAdminRole.Id, permission.Id, PermissionAction.All);
            await rolePermissionRepository.AddAsync(rolePermission);
        }

        return superAdminRole;
    }

    private static async Task SeedSuperAdminUserAsync(IServiceProvider services, Role superAdminRole)
    {
        var userRepository = services.GetRequiredService<IUserRepository>();
        var userRoleRepository = services.GetRequiredService<IUserRoleRepository>();
        var passwordHasher = services.GetRequiredService<IPasswordHasher<User>>();

        // Credentials come from configuration (SuperAdmin:Username/Email/Password) instead of
        // being hardcoded. Locally they live in the git-ignored appsettings.Development.json;
        // elsewhere set them as environment variables, e.g. SuperAdmin__Password.
        var configuration = services.GetRequiredService<IConfiguration>();
        var username = configuration["SuperAdmin:Username"] ?? "superadmin";
        var email = configuration["SuperAdmin:Email"] ?? "superadmin@fintara.local";
        var password = configuration["SuperAdmin:Password"];
        if (string.IsNullOrWhiteSpace(password) || password.Length < 12)
        {
            throw new InvalidOperationException(
                "SuperAdmin:Password must be configured (at least 12 characters) before the first run seeds the super admin.");
        }

        var superAdminUser = new User(
            username: username,
            email: email,
            passwordHash: "placeholder-replaced-below",
            firstName: "Super",
            lastName: "Admin",
            phoneNumber: null);

        var realPasswordHash = passwordHasher.HashPassword(superAdminUser, password);
        superAdminUser.SetPasswordHash(realPasswordHash);
        await userRepository.AddAsync(superAdminUser);

        var userRole = new UserRole(superAdminUser.Id, tenantId: null, superAdminRole.Id);
        await userRoleRepository.AddAsync(userRole);
    }

    // The menu tree the /me/menus endpoint filters per caller - mirrors what this app
    // actually has today (no Transactions/Reports yet, since those permissions/modules
    // don't exist in the seeded catalog above).
    public static async Task SeedMenusAsync(IServiceProvider services)
    {
        var menuRepository = services.GetRequiredService<IMenuRepository>();

        var existingMenus = await menuRepository.GetAllActiveAsync();
        if (existingMenus.Count > 0)
        {
            return;
        }

        await menuRepository.AddAsync(new Menu(parentId: null, name: "Dashboard", route: "/dashboard", icon: "dashboard", sortOrder: 1, resourceCode: null, isActive: true));

        var userManagement = new Menu(parentId: null, name: "User Management", route: null, icon: "users", sortOrder: 2, resourceCode: null, isActive: true);
        await menuRepository.AddAsync(userManagement);
        await menuRepository.AddAsync(new Menu(userManagement.Id, "Users", "/users", "user", 1, "user", isActive: true));
        await menuRepository.AddAsync(new Menu(userManagement.Id, "Roles", "/roles", "role", 2, "role", isActive: true));
        await menuRepository.AddAsync(new Menu(userManagement.Id, "Permissions", "/permissions", "permission", 3, "permission", isActive: true));

        await menuRepository.AddAsync(new Menu(parentId: null, name: "Branches", route: "/branches", icon: "branch", sortOrder: 3, resourceCode: "branch", isActive: true));
        await menuRepository.AddAsync(new Menu(parentId: null, name: "Tenants", route: "/tenants", icon: "tenant", sortOrder: 4, resourceCode: "tenant", isActive: true));
    }

    // Seeds one row per known module (plus the global default) at "Information" - the exact
    // level everything already behaves as today, so this never changes behavior on its own.
    // It just makes every row visibly present and directly editable from day one, instead of
    // only existing implicitly (via the appsettings.json/hardcoded fallback in Program.cs's
    // UseSerilog callback) until someone happens to insert it. Reuses
    // LogLevelSwitchRegistry.KnownModules so this list can never drift out of sync with the
    // one Serilog's per-module wiring actually uses.
    public static async Task SeedLogLevelSettingsAsync(IServiceProvider services)
    {
        var logLevelSettingsRepository = services.GetRequiredService<ILogLevelSettingsRepository>();

        var existingSettings = await logLevelSettingsRepository.GetAllAsync();
        if (existingSettings.Count > 0)
        {
            return;
        }

        await logLevelSettingsRepository.AddAsync(new LogLevelSetting(category: null, minimumLevel: "Information"));

        foreach (var module in LogLevelSwitchRegistry.KnownModules)
        {
            await logLevelSettingsRepository.AddAsync(new LogLevelSetting(category: module, minimumLevel: "Information"));
        }
    }
}
