using MediatR;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Roles;

public sealed class RolePermissionCommandHandler :
    IRequestHandler<AssignPermissionToRoleCommand>,
    IRequestHandler<RemovePermissionFromRoleCommand, bool>
{
    private readonly IRolePermissionRepository _rolePermissionRepository;
    private readonly ISuperAdminGuard _superAdminGuard;

    public RolePermissionCommandHandler(IRolePermissionRepository rolePermissionRepository, ISuperAdminGuard superAdminGuard)
    {
        _rolePermissionRepository = rolePermissionRepository;
        _superAdminGuard = superAdminGuard;
    }

    public async Task Handle(AssignPermissionToRoleCommand request, CancellationToken cancellationToken)
    {
        var existing = await _rolePermissionRepository.GetAsync(request.RoleId, request.PermissionId, cancellationToken);
        if (existing is not null)
        {
            existing.Grant(request.Actions);
            await _rolePermissionRepository.UpdateAsync(existing, cancellationToken);
            return;
        }

        var rolePermission = new RolePermission(request.RoleId, request.PermissionId, request.Actions);
        await _rolePermissionRepository.AddAsync(rolePermission, cancellationToken);
    }

    public async Task<bool> Handle(RemovePermissionFromRoleCommand request, CancellationToken cancellationToken)
    {
        var existing = await _rolePermissionRepository.GetAsync(request.RoleId, request.PermissionId, cancellationToken);
        if (existing is null)
        {
            return false;
        }

        var superAdminRoleId = await _superAdminGuard.GetSuperAdminRoleIdAsync(cancellationToken);
        if (superAdminRoleId is not null && request.RoleId == superAdminRoleId.Value)
        {
            throw new InvalidOperationException("Permissions cannot be revoked from the super-admin role.");
        }

        existing.Revoke(request.Actions);

        if (existing.AllowedActions == PermissionAction.None)
        {
            await _rolePermissionRepository.RemoveAsync(existing, cancellationToken);
        }
        else
        {
            await _rolePermissionRepository.UpdateAsync(existing, cancellationToken);
        }

        return true;
    }
}
