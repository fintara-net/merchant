using MediatR;

namespace PermissionApp.Application.Features.Permissions;

public sealed class ChangePermissionStatusHandler : IRequestHandler<ChangePermissionStatusCommand, bool>
{
    private readonly IPermissionRepository _permissionRepository;

    public ChangePermissionStatusHandler(IPermissionRepository permissionRepository)
    {
        _permissionRepository = permissionRepository;
    }

    public async Task<bool> Handle(ChangePermissionStatusCommand request, CancellationToken cancellationToken)
    {
        var permission = await _permissionRepository.GetByIdAsync(request.Id, cancellationToken);
        if (permission is null)
        {
            return false;
        }

        if (request.IsActive)
        {
            permission.Activate();
        }
        else
        {
            permission.Deactivate();
        }

        await _permissionRepository.UpdateAsync(permission, cancellationToken);
        return true;
    }
}
