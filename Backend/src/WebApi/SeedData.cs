using Microsoft.AspNetCore.Identity;
using PermissionApp.Application.Features.Branches;
using PermissionApp.Application.Features.LogLevelSettings;
using PermissionApp.Application.Features.Menus;
using PermissionApp.Application.Features.Permissions;
using PermissionApp.Application.Features.Roles;
using PermissionApp.Application.Features.Tenants;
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

        var existingSystemRoles = await roleRepository.GetByTenantIdAsync(null);
        if (existingSystemRoles.Count > 0)
        {
            return;
        }

        var permissionRepository = services.GetRequiredService<IPermissionRepository>();
        var rolePermissionRepository = services.GetRequiredService<IRolePermissionRepository>();
        var userRepository = services.GetRequiredService<IUserRepository>();
        var userRoleRepository = services.GetRequiredService<IUserRoleRepository>();
        var passwordHasher = services.GetRequiredService<IPasswordHasher<User>>();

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

        var superAdminUser = new User(
            username: "superadmin",
            email: "superadmin@permissionapp.local",
            passwordHash: "placeholder-replaced-below",
            firstName: "Super",
            lastName: "Admin",
            phoneNumber: null);

        var realPasswordHash = passwordHasher.HashPassword(superAdminUser, "ChangeMe123!");
        superAdminUser.SetPasswordHash(realPasswordHash);
        await userRepository.AddAsync(superAdminUser);

        var userRole = new UserRole(superAdminUser.Id, tenantId: null, superAdminRole.Id);
        await userRoleRepository.AddAsync(userRole);
    }

    // Simulates a Super Admin having already onboarded two banks - each gets its own tenant,
    // a couple of branches, a tenant-scoped "Tenant Admin" role (reusing the permission catalog
    // SeedSuperAdminAsync already created), and one admin user to log in and test GET/PUT with.
    // Resources not listed here (tenant, permission) get no grant at all - matches what the
    // original per-action code list implied.
    private static readonly Dictionary<string, PermissionAction> TenantAdminPermissionMasks = new()
    {
        ["user"] = PermissionAction.Create | PermissionAction.Read | PermissionAction.Update,
        ["role"] = PermissionAction.Create | PermissionAction.Read | PermissionAction.Update,
        ["branch"] = PermissionAction.Create | PermissionAction.Read | PermissionAction.Update
    };

    public static async Task SeedSampleTenantsAsync(IServiceProvider services)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();

        var existingTenants = await tenantRepository.GetAllAsync();
        if (existingTenants.Any(t => t.Code == "ABC"))
        {
            return;
        }

        var branchRepository = services.GetRequiredService<IBranchRepository>();
        var roleRepository = services.GetRequiredService<IRoleRepository>();
        var rolePermissionRepository = services.GetRequiredService<IRolePermissionRepository>();
        var permissionRepository = services.GetRequiredService<IPermissionRepository>();
        var userRepository = services.GetRequiredService<IUserRepository>();
        var userTenantRepository = services.GetRequiredService<IUserTenantRepository>();
        var userRoleRepository = services.GetRequiredService<IUserRoleRepository>();
        var userBranchRepository = services.GetRequiredService<IUserBranchRepository>();
        var passwordHasher = services.GetRequiredService<IPasswordHasher<User>>();

        var allPermissions = await permissionRepository.GetAllAsync();

        async Task SeedBankAsync(string tenantName, string tenantCode, (string Name, string Code)[] branches, string username)
        {
            var tenant = new Tenant(tenantName, tenantCode, description: null);
            await tenantRepository.AddAsync(tenant);

            var createdBranches = new List<Branch>();
            foreach (var (name, code) in branches)
            {
                var branch = new Branch(tenant.Id, name, code);
                await branchRepository.AddAsync(branch);
                createdBranches.Add(branch);
            }

            var role = new Role(
                tenant.Id,
                "Tenant Admin",
                "tenant-admin",
                "Manages users, roles, and branches within this tenant.",
                isSystemRole: false,
                isActive: true);
            await roleRepository.AddAsync(role);

            foreach (var permission in allPermissions)
            {
                if (TenantAdminPermissionMasks.TryGetValue(permission.Code, out var mask))
                {
                    await rolePermissionRepository.AddAsync(new RolePermission(role.Id, permission.Id, mask));
                }
            }

            var user = new User(username, $"{username}@permissionapp.local", "placeholder-replaced-below", "Admin", tenantCode, phoneNumber: null);
            var realPasswordHash = passwordHasher.HashPassword(user, "ChangeMe123!");
            user.SetPasswordHash(realPasswordHash);
            await userRepository.AddAsync(user);

            await userTenantRepository.AddAsync(new UserTenant(user.Id, tenant.Id, isDefault: true, isActive: true));
            await userRoleRepository.AddAsync(new UserRole(user.Id, tenant.Id, role.Id));

            if (createdBranches.Count > 0)
            {
                await userBranchRepository.AddAsync(new UserBranch(user.Id, tenant.Id, createdBranches[0].Id, isActive: true));
            }
        }

        await SeedBankAsync("ABC Bank", "ABC", new[] { ("Kathmandu", "KTM"), ("Pokhara", "PKR") }, "admin.abc");
        await SeedBankAsync("XYZ Finance", "XYZ", new[] { ("Biratnagar", "BRT") }, "admin.xyz");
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
