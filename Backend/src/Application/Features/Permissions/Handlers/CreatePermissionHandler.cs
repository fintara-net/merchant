using MediatR;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Permissions;

public sealed class CreatePermissionHandler : IRequestHandler<CreatePermissionCommand, Guid>
{
    private readonly IPermissionRepository _permissionRepository;

    public CreatePermissionHandler(IPermissionRepository permissionRepository)
    {
        _permissionRepository = permissionRepository;
    }

    public async Task<Guid> Handle(CreatePermissionCommand request, CancellationToken cancellationToken)
    {
        var permission = new Permission(
            request.Code,
            request.Name,
            request.Module,
            request.Description,
            request.IsSystemPermission,
            isActive: true);

        await _permissionRepository.AddAsync(permission, cancellationToken);
        return permission.Id;
    }
}
