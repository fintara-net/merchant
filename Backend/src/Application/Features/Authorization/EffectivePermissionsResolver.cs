using PermissionApp.Application.Features.Permissions;
using PermissionApp.Application.Features.Roles;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Authorization;

public sealed class EffectivePermissionsResolver : IEffectivePermissionsResolver
{
    // These are the ones that actually let you walk User -> Role -> Permission.
    // IUserRepository/IRoleRepository/IPermissionRepository each only know how to fetch
    // ONE entity by ITS OWN id - they can't tell you "which roles does this user have".
    // That's what the join-table repos (IUserRoleRepository, IRolePermissionRepository) are for.
    private readonly IUserRoleRepository _userRoleRepository;
    private readonly IRolePermissionRepository _rolePermissionRepository;
    private readonly IPermissionRepository _permissionRepository;
    private readonly IRoleRepository _roleRepository;
    private readonly IUserRepository _userRepository;

    // Scoped: one request. Its permission checks then look each user up only once
    private readonly Dictionary<Guid, bool> _isSuperAdmin = [];

    public EffectivePermissionsResolver(
        IUserRoleRepository userRoleRepository,
        IRolePermissionRepository rolePermissionRepository,
        IPermissionRepository permissionRepository,
        IRoleRepository roleRepository,
        IUserRepository userRepository)
    {
        _userRoleRepository = userRoleRepository;
        _rolePermissionRepository = rolePermissionRepository;
        _permissionRepository = permissionRepository;
        _roleRepository = roleRepository;
        _userRepository = userRepository;
    }

    public async Task<IReadOnlyDictionary<string, PermissionAction>> ResolveAsync(Guid userId, Guid? tenantId, CancellationToken cancellationToken = default)
    {
        // The super admin can do everything, whatever its role's rows say: editing or emptying
        // the Super Admin role on the Roles page must never lock Fintara out
        if (await IsSuperAdminAsync(userId, cancellationToken))
        {
            var everything = await _permissionRepository.GetAllAsync(cancellationToken);
            return everything.ToDictionary(p => p.Code, _ => PermissionAction.All);
        }

        // Step 1: get this user's role ids (tenant-scoped, or system-wide if tenantId is null).
        var roleIds = await ResolveRoleIdsAsync(userId, tenantId, cancellationToken);

        // Step 2: for EACH role id, grab that role's RolePermission rows (one per granted
        // resource, each carrying an AllowedActions bitmask). "Effective" access across a
        // user's roles is the bitwise OR of every role's mask for the same resource - so a
        // resource granted Read by one role and Update by another ends up with both bits.
        var effectiveByPermissionId = new Dictionary<Guid, PermissionAction>();
        foreach (var roleId in roleIds)
        {
            var rolePermissions = await _rolePermissionRepository.GetByRoleAsync(roleId, cancellationToken);
            foreach (var rolePermission in rolePermissions)
            {
                effectiveByPermissionId.TryGetValue(rolePermission.PermissionId, out var existingMask);
                effectiveByPermissionId[rolePermission.PermissionId] = existingMask | rolePermission.AllowedActions;
            }
        }

        // Step 3: PermissionId is a Permission (resource) row's id, not its resource CODE.
        // The caller needs to key by a string like "branch", so resolve each id to its
        // Permission.Code and key the result dictionary by that instead.
        var effectiveByResourceCode = new Dictionary<string, PermissionAction>();
        foreach (var (permissionId, mask) in effectiveByPermissionId)
        {
            var permission = await _permissionRepository.GetByIdAsync(permissionId, cancellationToken);
            if (permission is not null)
            {
                effectiveByResourceCode[permission.Code] = mask;
            }
        }

        return effectiveByResourceCode;
    }

    public async Task<IReadOnlyList<string>> ResolveRoleCodesAsync(Guid userId, Guid? tenantId, CancellationToken cancellationToken = default)
    {
        var roleIds = await ResolveRoleIdsAsync(userId, tenantId, cancellationToken);

        var roleCodes = new List<string>();
        foreach (var roleId in roleIds)
        {
            var role = await _roleRepository.GetByIdAsync(roleId, cancellationToken);
            if (role is not null)
            {
                roleCodes.Add(role.Code);
            }
        }

        return roleCodes;
    }

    private async Task<bool> IsSuperAdminAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (!_isSuperAdmin.TryGetValue(userId, out var isSuperAdmin))
        {
            var user = await _userRepository.GetByIdAsync(userId, cancellationToken);
            isSuperAdmin = user?.Type == UserType.SuperAdmin;
            _isSuperAdmin[userId] = isSuperAdmin;
        }
        return isSuperAdmin;
    }

    private async Task<IReadOnlyList<Guid>> ResolveRoleIdsAsync(Guid userId, Guid? tenantId, CancellationToken cancellationToken)
    {
        // This part you already got right conceptually in MeQueryHandler - same branch:
        // tenantId given -> GetRoleIdsAsync(userId, tenantId.Value)
        // tenantId null   -> GetSystemRoleIdsAsync(userId)  (this is the Super Admin / system-role case)
        return tenantId is not null
            ? await _userRoleRepository.GetRoleIdsAsync(userId, tenantId.Value, cancellationToken)
            : await _userRoleRepository.GetSystemRoleIdsAsync(userId, cancellationToken);
    }
}
