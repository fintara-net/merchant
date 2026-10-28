using MediatR;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Roles;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Users;

public sealed class UserRoleHandler :
    IRequestHandler<AssignRoleToUserCommand>,
    IRequestHandler<RemoveRoleFromUserCommand, bool>,
    IRequestHandler<GetUserRolesQuery, IReadOnlyList<Guid>>,
    IRequestHandler<GetSystemUserRolesQuery, IReadOnlyList<Guid>>
{
    private readonly IUserRoleRepository _userRoleRepository;
    private readonly IRoleRepository _roleRepository;
    private readonly ISuperAdminGuard _superAdminGuard;

    public UserRoleHandler(IUserRoleRepository userRoleRepository, IRoleRepository roleRepository, ISuperAdminGuard superAdminGuard)
    {
        _userRoleRepository = userRoleRepository;
        _roleRepository = roleRepository;
        _superAdminGuard = superAdminGuard;
    }

    public async Task Handle(AssignRoleToUserCommand request, CancellationToken cancellationToken)
    {
        var role = await _roleRepository.GetByIdAsync(request.RoleId, cancellationToken);
        if (role is null)
        {
            throw new InvalidOperationException("Role not found.");
        }

        if (role.IsSystemRole && request.TenantId is not null)
        {
            throw new InvalidOperationException("System roles cannot be assigned within a tenant.");
        }

        if (!role.IsSystemRole && request.TenantId is null)
        {
            throw new InvalidOperationException("Tenant-scoped roles must be assigned within a tenant.");
        }

        var existing = await _userRoleRepository.GetAsync(request.UserId, request.TenantId, request.RoleId, cancellationToken);
        if (existing is not null)
        {
            throw new InvalidOperationException("This role is already assigned to the user.");
        }

        var userRole = new UserRole(request.UserId, request.TenantId, request.RoleId);
        await _userRoleRepository.AddAsync(userRole, cancellationToken);
    }

    public async Task<bool> Handle(RemoveRoleFromUserCommand request, CancellationToken cancellationToken)
    {
        var existing = await _userRoleRepository.GetAsync(request.UserId, request.TenantId, request.RoleId, cancellationToken);
        if (existing is null)
        {
            return false;
        }

        var superAdminRoleId = await _superAdminGuard.GetSuperAdminRoleIdAsync(cancellationToken);
        if (superAdminRoleId is not null && request.RoleId == superAdminRoleId.Value)
        {
            throw new InvalidOperationException("The super-admin role assignment cannot be removed.");
        }

        await _userRoleRepository.RemoveAsync(existing, cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<Guid>> Handle(GetUserRolesQuery request, CancellationToken cancellationToken)
    {
        return await _userRoleRepository.GetRoleIdsAsync(request.UserId, request.TenantId, cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> Handle(GetSystemUserRolesQuery request, CancellationToken cancellationToken)
    {
        return await _userRoleRepository.GetSystemRoleIdsAsync(request.UserId, cancellationToken);
    }
}
