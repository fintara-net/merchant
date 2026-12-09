using FluentValidation;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Permissions;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Roles;

public sealed record PermissionCatalogueAction(string Key, string Label);

/// <param name="BankActions">The action keys the Bank role may hold here; empty when banks can't use the area.</param>
public sealed record PermissionCatalogueArea(
    string Code,
    string Name,
    bool AllowedForMerchants,
    IReadOnlyList<PermissionCatalogueAction> Actions,
    IReadOnlyList<string> BankActions);

/// <param name="AppliesTo">"fintara", "bank" or "merchant".</param>
/// <param name="Permissions">Ticked actions per area, e.g. { "transactions": ["read", "export"] }.</param>
public sealed record ManagedRoleResponse(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    string AppliesTo,
    bool IsBuiltIn,
    bool IsActive,
    int UserCount,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Permissions);

/// <summary>What the role may do. Where its users work is chosen per user, not here.</summary>
public sealed record SaveRoleRequest(
    string Name,
    string? Description,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Permissions);

public sealed class SaveRoleRequestValidator : AbstractValidator<SaveRoleRequest>
{
    public SaveRoleRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Role name is required")
            .Must(name => name is null || name.Trim().Length is >= 2 and <= 100)
            .WithMessage("Use 2 to 100 characters");
        RuleFor(x => x.Description).MaximumLength(300).WithMessage("Use at most 300 characters");
        RuleFor(x => x.Permissions).NotNull().WithMessage("Select at least one permission");
    }
}

/// <summary>
/// The Roles page. Only the super admin manages roles, and every role's permissions can be
/// edited. Custom roles are shared by all merchants. Only the super admin role can hold an area
/// that shows other organisations' data; the super admin's own access doesn't depend on its rows
/// (EffectivePermissionsResolver).
/// </summary>
public sealed class RoleManagementService
{
    private readonly IRoleRepository _roles;
    private readonly IRolePermissionRepository _rolePermissions;
    private readonly IPermissionRepository _permissions;
    private readonly IUserRoleRepository _userRoles;
    private readonly IUserRepository _users;
    private readonly ITransactionRunner _transaction;
    private readonly IAuditLog _audit;

    public RoleManagementService(
        IRoleRepository roles,
        IRolePermissionRepository rolePermissions,
        IPermissionRepository permissions,
        IUserRoleRepository userRoles,
        IUserRepository users,
        ITransactionRunner transaction,
        IAuditLog audit)
    {
        _roles = roles;
        _rolePermissions = rolePermissions;
        _permissions = permissions;
        _userRoles = userRoles;
        _users = users;
        _transaction = transaction;
        _audit = audit;
    }

    public static IReadOnlyList<PermissionCatalogueArea> GetCatalogue() =>
        PermissionCatalogue.Areas
            .Select(area => new PermissionCatalogueArea(area.Code, area.Name, area.AllowedForMerchants,
                area.Actions.Select(a => new PermissionCatalogueAction(a.Key, a.Label)).ToList(),
                area.BankActions ?? []))
            .ToList();

    public async Task<IReadOnlyList<ManagedRoleResponse>> ListAsync(Guid callerId, CancellationToken cancellationToken)
    {
        await RequireSuperAdminAsync(callerId, cancellationToken);
        var roles = await _roles.GetByTenantIdAsync(tenantId: null, cancellationToken);
        var counts = await _userRoles.GetUserCountsByRoleAsync(cancellationToken);

        var responses = new List<ManagedRoleResponse>();
        foreach (var role in roles.OrderBy(r => DashboardRoles.IsBuiltIn(r.Code) ? 0 : 1).ThenBy(r => r.Name))
        {
            responses.Add(await ToResponseAsync(role, counts.GetValueOrDefault(role.Id), cancellationToken));
        }
        return responses;
    }

    public async Task<ManagedRoleResponse> CreateAsync(Guid callerId, SaveRoleRequest request, CancellationToken cancellationToken)
    {
        await RequireSuperAdminAsync(callerId, cancellationToken);
        var name = request.Name.Trim();
        var grants = ParseGrants(roleCode: null, request.Permissions);
        await CheckNameIsFreeAsync(name, exceptId: null, cancellationToken);

        var role = new Role(tenantId: null, name, $"custom-{Guid.NewGuid():N}"[..31], Clean(request.Description), isSystemRole: true, isActive: true);
        await _transaction.RunAsync(async () =>
        {
            await _roles.AddAsync(role, cancellationToken);
            await SaveGrantsAsync(role.Id, grants, cancellationToken);
            await _audit.WriteAsync(callerId, "role.created", "Role", role.Id,
                new { role.Name, Permissions = request.Permissions }, cancellationToken);
            return role;
        }, cancellationToken);

        return await ToResponseAsync(role, userCount: 0, cancellationToken);
    }

    public async Task<ManagedRoleResponse> UpdateAsync(Guid callerId, Guid id, SaveRoleRequest request, CancellationToken cancellationToken)
    {
        await RequireSuperAdminAsync(callerId, cancellationToken);
        var role = await GetRoleAsync(id, cancellationToken);
        var name = request.Name.Trim();
        var grants = ParseGrants(role.Code, request.Permissions);
        await CheckNameIsFreeAsync(name, exceptId: role.Id, cancellationToken);

        var counts = await _userRoles.GetUserCountsByRoleAsync(cancellationToken);

        await _transaction.RunAsync(async () =>
        {
            role.UpdateDetails(name, Clean(request.Description));
            await _roles.UpdateAsync(role, cancellationToken);
            await SaveGrantsAsync(role.Id, grants, cancellationToken);
            await _audit.WriteAsync(callerId, "role.updated", "Role", role.Id,
                new { role.Name, Permissions = request.Permissions }, cancellationToken);
            return role;
        }, cancellationToken);

        return await ToResponseAsync(role, counts.GetValueOrDefault(role.Id), cancellationToken);
    }

    public async Task<ManagedRoleResponse> SetActiveAsync(Guid callerId, Guid id, bool active, CancellationToken cancellationToken)
    {
        await RequireSuperAdminAsync(callerId, cancellationToken);
        var role = await GetRoleAsync(id, cancellationToken);
        var counts = await _userRoles.GetUserCountsByRoleAsync(cancellationToken);
        var userCount = counts.GetValueOrDefault(role.Id);
        if (!active && userCount > 0)
        {
            throw RoleError("Move this role's users to another role before deactivating it.");
        }

        if (active) role.Activate();
        else role.Deactivate();
        await _roles.UpdateAsync(role, cancellationToken);
        await _audit.WriteAsync(callerId, active ? "role.activated" : "role.deactivated", "Role", role.Id,
            new { role.Name }, cancellationToken);
        return await ToResponseAsync(role, userCount, cancellationToken);
    }

    public async Task DeleteAsync(Guid callerId, Guid id, CancellationToken cancellationToken)
    {
        await RequireSuperAdminAsync(callerId, cancellationToken);
        var role = await GetRoleAsync(id, cancellationToken);
        if (DashboardRoles.IsBuiltIn(role.Code))
        {
            throw RoleError("Built-in roles can't be deleted.");
        }

        var counts = await _userRoles.GetUserCountsByRoleAsync(cancellationToken);
        if (counts.GetValueOrDefault(role.Id) > 0)
        {
            throw RoleError("Move this role's users to another role before deleting it.");
        }

        await _transaction.RunAsync(async () =>
        {
            await _audit.WriteAsync(callerId, "role.deleted", "Role", role.Id, new { role.Name }, cancellationToken);
            await _roles.DeleteAsync(role, cancellationToken);
            return role;
        }, cancellationToken);
    }

    /// <summary>
    /// Turns ticked actions into permission masks. Only the super admin role may hold areas that
    /// show every organisation's data. The Bank role may only hold what bank users can use
    /// (PermissionAreaDefinition.BankActions). Any ticked action also grants View, because the page
    /// can't be used without it.
    /// </summary>
    private static Dictionary<string, PermissionAction> ParseGrants(
        string? roleCode, IReadOnlyDictionary<string, IReadOnlyList<string>> permissions)
    {
        var grants = new Dictionary<string, PermissionAction>();
        foreach (var (areaCode, actionKeys) in permissions)
        {
            if (actionKeys.Count == 0)
            {
                continue;
            }

            var area = PermissionCatalogue.Areas.FirstOrDefault(a => a.Code == areaCode)
                ?? throw PermissionsError("One of the selected permissions doesn't exist.");
            if (!area.AllowedForMerchants && roleCode != DashboardRoles.SuperAdmin)
            {
                throw PermissionsError($"Only the Super Admin role can include {area.Name}.");
            }
            if (roleCode == DashboardRoles.Bank && (area.BankActions is null || actionKeys.Any(k => !area.BankActions.Contains(k))))
            {
                throw PermissionsError(area.BankActions is null
                    ? $"Bank users can't use {area.Name}."
                    : $"Bank users can only {string.Join(" and ", area.Actions.Where(a => area.BankActions.Contains(a.Key)).Select(a => a.Label.ToLowerInvariant()))} in {area.Name}.");
            }

            var mask = PermissionAction.Read;
            foreach (var key in actionKeys)
            {
                var action = area.Actions.FirstOrDefault(a => a.Key == key)
                    ?? throw PermissionsError("One of the selected permissions doesn't exist.");
                mask |= action.Action;
            }
            grants[area.Code] = mask;
        }

        return grants.Count > 0 ? grants : throw PermissionsError("Select at least one permission.");
    }

    private async Task SaveGrantsAsync(Guid roleId, Dictionary<string, PermissionAction> grants, CancellationToken cancellationToken)
    {
        var permissions = await _permissions.GetAllAsync(cancellationToken);
        var existing = await _rolePermissions.GetByRoleAsync(roleId, cancellationToken);
        var kept = new HashSet<Guid>();

        foreach (var (areaCode, mask) in grants)
        {
            var permission = permissions.FirstOrDefault(p => p.Code == areaCode)
                ?? throw new InvalidOperationException($"The {areaCode} permission has not been seeded.");
            kept.Add(permission.Id);

            var current = existing.FirstOrDefault(rp => rp.PermissionId == permission.Id);
            if (current is null)
            {
                await _rolePermissions.AddAsync(new RolePermission(roleId, permission.Id, mask), cancellationToken);
            }
            else
            {
                current.Revoke(PermissionAction.All);
                current.Grant(mask);
                await _rolePermissions.UpdateAsync(current, cancellationToken);
            }
        }

        foreach (var removed in existing.Where(rp => !kept.Contains(rp.PermissionId)))
        {
            await _rolePermissions.RemoveAsync(removed, cancellationToken);
        }
    }

    private async Task<ManagedRoleResponse> ToResponseAsync(Role role, int userCount, CancellationToken cancellationToken)
    {
        var permissions = await _permissions.GetAllAsync(cancellationToken);
        var grants = await _rolePermissions.GetByRoleAsync(role.Id, cancellationToken);

        var ticked = new Dictionary<string, IReadOnlyList<string>>();
        foreach (var area in PermissionCatalogue.Areas)
        {
            var permission = permissions.FirstOrDefault(p => p.Code == area.Code);
            var grant = grants.FirstOrDefault(g => g.PermissionId == permission?.Id);
            if (grant is null)
            {
                continue;
            }

            var keys = area.Actions.Where(a => grant.AllowedActions.Has(a.Action)).Select(a => a.Key).ToList();
            if (keys.Count > 0)
            {
                ticked[area.Code] = keys;
            }
        }

        var appliesTo = role.Code switch
        {
            DashboardRoles.SuperAdmin => "fintara",
            DashboardRoles.Bank => "bank",
            _ => "merchant"
        };
        return new ManagedRoleResponse(role.Id, role.Code, role.Name, role.Description, appliesTo,
            DashboardRoles.IsBuiltIn(role.Code), role.IsActive, userCount, ticked);
    }

    private async Task CheckNameIsFreeAsync(string name, Guid? exceptId, CancellationToken cancellationToken)
    {
        var roles = await _roles.GetByTenantIdAsync(tenantId: null, cancellationToken);
        if (roles.Any(r => r.Id != exceptId && string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ConflictException(new Dictionary<string, string> { ["name"] = "A role with this name already exists" });
        }
    }

    private async Task RequireSuperAdminAsync(Guid callerId, CancellationToken cancellationToken)
    {
        var caller = await _users.GetByIdAsync(callerId, cancellationToken);
        if (caller?.Type != UserType.SuperAdmin)
        {
            throw new ForbiddenAccessException("Only the super admin can manage roles.");
        }
    }

    private async Task<Role> GetRoleAsync(Guid id, CancellationToken cancellationToken)
    {
        var role = await _roles.GetByIdAsync(id, cancellationToken);
        return role is not null && role.TenantId is null ? role : throw new NotFoundException("Role not found.");
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static ConflictException RoleError(string message) =>
        new(new Dictionary<string, string> { ["root"] = message });

    private static ConflictException PermissionsError(string message) =>
        new(new Dictionary<string, string> { ["permissions"] = message });
}
