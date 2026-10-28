using MediatR;

namespace PermissionApp.Application.Features.Roles;

public sealed class RoleQueryHandler :
    IRequestHandler<GetRoleByIdQuery, RoleResponse?>,
    IRequestHandler<ListRolesQuery, IReadOnlyList<RoleResponse>>
{
    private readonly IRoleRepository _roleRepository;

    public RoleQueryHandler(IRoleRepository roleRepository)
    {
        _roleRepository = roleRepository;
    }

    public async Task<RoleResponse?> Handle(GetRoleByIdQuery request, CancellationToken cancellationToken)
    {
        var role = await _roleRepository.GetByIdAsync(request.Id, cancellationToken);
        return role is null ? null : RoleMapper.ToResponse(role);
    }

    public async Task<IReadOnlyList<RoleResponse>> Handle(ListRolesQuery request, CancellationToken cancellationToken)
    {
        var roles = await _roleRepository.GetByTenantIdAsync(request.TenantId, cancellationToken);
        return roles.Select(RoleMapper.ToResponse).ToList();
    }
}
