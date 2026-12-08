using PermissionApp.Application.Features.Authorization;
using Microsoft.AspNetCore.Identity;
using PermissionApp.Application.Features.LogLevelSettings;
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
        var userRepository = services.GetRequiredService<IUserRepository>();

        // Roles and permissions are checked one by one, so new ones are added to an existing
        // database and a first run that stopped halfway finishes on the next run.
        var superAdminRole = await EnsureRolesAndPermissionsAsync(services);

        // Only ever seed into an empty user table: there is exactly one super admin.
        if ((await userRepository.GetAllAsync()).Count > 0)
        {
            return;
        }

        await SeedSuperAdminUserAsync(services, superAdminRole);
    }

    /// <summary>
    /// Makes sure every permission and the fixed roles exist: super admin (everything), bank
    /// (see DashboardRoles.OrganisationGrants) and the merchant roles (DashboardRoles.MerchantRoles).
    /// Never removes anything an admin added.
    /// </summary>
    private static async Task<Role> EnsureRolesAndPermissionsAsync(IServiceProvider services)
    {
        var roleRepository = services.GetRequiredService<IRoleRepository>();
        var permissionRepository = services.GetRequiredService<IPermissionRepository>();
        var rolePermissionRepository = services.GetRequiredService<IRolePermissionRepository>();

        var existing = (await permissionRepository.GetAllAsync()).ToDictionary(p => p.Code);
        var allResources = Resources
            .Concat(DashboardResources.All.Select(r => (Resource: r.Code, Module: r.Name)))
            .ToList();
        foreach (var (resource, module) in allResources)
        {
            if (existing.ContainsKey(resource))
            {
                continue;
            }

            var permission = new Permission(resource, module, module, description: null, isSystemPermission: true, isActive: true);
            await permissionRepository.AddAsync(permission);
            existing[resource] = permission;
        }

        async Task<Role> EnsureRoleAsync(string code, string name, string description)
        {
            var role = await roleRepository.GetByCodeAsync(code, tenantId: null);
            if (role is not null)
            {
                return role;
            }

            role = new Role(tenantId: null, name, code, description, isSystemRole: true, isActive: true);
            await roleRepository.AddAsync(role);
            return role;
        }

        async Task GrantAsync(Role role, string resource, PermissionAction actions)
        {
            var permission = existing[resource];
            var grant = await rolePermissionRepository.GetAsync(role.Id, permission.Id);
            if (grant is null)
            {
                await rolePermissionRepository.AddAsync(new RolePermission(role.Id, permission.Id, actions));
            }
            else if (!grant.AllowedActions.Has(actions))
            {
                grant.Grant(actions);
                await rolePermissionRepository.UpdateAsync(grant);
            }
        }

        // Every role's grants are only a starting point, given when the role is first created:
        // after that the Roles page owns them and restarts keep its changes. The super admin's
        // own access doesn't depend on its rows (EffectivePermissionsResolver).
        var superAdminIsNew = await roleRepository.GetByCodeAsync(DashboardRoles.SuperAdmin, tenantId: null) is null;
        var superAdminRole = await EnsureRoleAsync(DashboardRoles.SuperAdmin, "Super Admin", "Fintara staff: sees and manages everything.");
        if (superAdminIsNew)
        {
            // All = -1 (every bit, including any action added in the future) - see PermissionAction.
            foreach (var resource in existing.Keys)
            {
                await GrantAsync(superAdminRole, resource, PermissionAction.All);
            }
        }

        var bankIsNew = await roleRepository.GetByCodeAsync(DashboardRoles.Bank, tenantId: null) is null;
        var bankRole = await EnsureRoleAsync(DashboardRoles.Bank, "Bank", "Bank staff: their own bank's transactions and users, read-only.");
        if (bankIsNew)
        {
            foreach (var (resource, actions) in DashboardRoles.OrganisationGrants)
            {
                await GrantAsync(bankRole, resource, actions);
            }
        }

        foreach (var definition in DashboardRoles.MerchantRoles)
        {
            var isNew = await roleRepository.GetByCodeAsync(definition.Code, tenantId: null) is null;
            var role = await EnsureRoleAsync(definition.Code, definition.Name, definition.Description);

            if (!isNew)
            {
                continue;
            }

            foreach (var (resource, actions) in definition.Grants)
            {
                await GrantAsync(role, resource, actions);
            }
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
            phoneNumber: null,
            type: UserType.SuperAdmin,
            organisationId: null);

        var realPasswordHash = passwordHasher.HashPassword(superAdminUser, password);
        superAdminUser.SetPasswordHash(realPasswordHash);
        await userRepository.AddAsync(superAdminUser);

        var userRole = new UserRole(superAdminUser.Id, tenantId: null, superAdminRole.Id);
        await userRoleRepository.AddAsync(userRole);
    }

    // The menu tree the /me/menus endpoint filters per caller - mirrors what this app
    // actually has today (no Transactions/Reports yet, since those permissions/modules
    // don't exist in the seeded catalog above).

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
