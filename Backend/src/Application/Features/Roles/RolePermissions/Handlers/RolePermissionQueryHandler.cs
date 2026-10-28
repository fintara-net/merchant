using MediatR;

namespace PermissionApp.Application.Features.Roles;

public sealed class RolePermissionQueryHandler : IRequestHandler<GetRolePermissionsQuery, IReadOnlyList<RolePermissionGrant>>
{
    private readonly IRolePermissionRepository _rolePermissionRepository;

    public RolePermissionQueryHandler(IRolePermissionRepository rolePermissionRepository)
    {
        _rolePermissionRepository = rolePermissionRepository;
    }

    public async Task<IReadOnlyList<RolePermissionGrant>> Handle(GetRolePermissionsQuery request, CancellationToken cancellationToken)
    {
        var rolePermissions = await _rolePermissionRepository.GetByRoleAsync(request.RoleId, cancellationToken);
        return rolePermissions.Select(rp => new RolePermissionGrant(rp.PermissionId, rp.AllowedActions)).ToList();
    }
}
