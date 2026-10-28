using MediatR;

namespace PermissionApp.Application.Features.Permissions;

public sealed class PermissionQueryHandler :
    IRequestHandler<GetPermissionByIdQuery, PermissionResponse?>,
    IRequestHandler<ListPermissionsQuery, IReadOnlyList<PermissionResponse>>,
    IRequestHandler<GetPermissionModulesQuery, IReadOnlyList<string>>
{
    private readonly IPermissionRepository _permissionRepository;

    public PermissionQueryHandler(IPermissionRepository permissionRepository)
    {
        _permissionRepository = permissionRepository;
    }

    public async Task<PermissionResponse?> Handle(GetPermissionByIdQuery request, CancellationToken cancellationToken)
    {
        var permission = await _permissionRepository.GetByIdAsync(request.Id, cancellationToken);
        return permission is null ? null : PermissionMapper.ToResponse(permission);
    }

    public async Task<IReadOnlyList<PermissionResponse>> Handle(ListPermissionsQuery request, CancellationToken cancellationToken)
    {
        var permissions = await _permissionRepository.GetAllAsync(cancellationToken);
        return permissions.Select(PermissionMapper.ToResponse).ToList();
    }

    public async Task<IReadOnlyList<string>> Handle(GetPermissionModulesQuery request, CancellationToken cancellationToken)
    {
        return await _permissionRepository.GetDistinctModulesAsync(cancellationToken);
    }
}
