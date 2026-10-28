using MediatR;

namespace PermissionApp.Application.Features.Permissions;

public sealed class DeletePermissionHandler : IRequestHandler<DeletePermissionCommand, bool>
{
    private readonly IPermissionRepository _permissionRepository;

    public DeletePermissionHandler(IPermissionRepository permissionRepository)
    {
        _permissionRepository = permissionRepository;
    }

    public async Task<bool> Handle(DeletePermissionCommand request, CancellationToken cancellationToken)
    {
        var permission = await _permissionRepository.GetByIdAsync(request.Id, cancellationToken);
        if (permission is null)
        {
            return false;
        }

        await _permissionRepository.DeleteAsync(permission, cancellationToken);
        return true;
    }
}
