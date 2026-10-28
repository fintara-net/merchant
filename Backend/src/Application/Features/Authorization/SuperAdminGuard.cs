using PermissionApp.Application.Features.Roles;
using PermissionApp.Application.Features.Users;

namespace PermissionApp.Application.Features.Authorization;

public sealed class SuperAdminGuard : ISuperAdminGuard
{
    private const string SuperAdminRoleCode = "super-admin";

    private readonly IRoleRepository _roleRepository;
    private readonly IUserRoleRepository _userRoleRepository;

    public SuperAdminGuard(IRoleRepository roleRepository, IUserRoleRepository userRoleRepository)
    {
        _roleRepository = roleRepository;
        _userRoleRepository = userRoleRepository;
    }

    public async Task<Guid?> GetSuperAdminRoleIdAsync(CancellationToken cancellationToken = default)
    {
        var role = await _roleRepository.GetByCodeAsync(SuperAdminRoleCode, tenantId: null, cancellationToken);
        return role?.Id;
    }

    public async Task<bool> IsProtectedSuperAdminAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var superAdminRoleId = await GetSuperAdminRoleIdAsync(cancellationToken);
        if (superAdminRoleId is null)
        {
            return false;
        }

        var membership = await _userRoleRepository.GetAsync(userId, tenantId: null, superAdminRoleId.Value, cancellationToken);
        return membership is not null;
    }
}
