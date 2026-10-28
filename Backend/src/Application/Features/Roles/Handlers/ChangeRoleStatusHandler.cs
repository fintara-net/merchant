using MediatR;
using PermissionApp.Application.Features.Authorization;

namespace PermissionApp.Application.Features.Roles;

public sealed class ChangeRoleStatusHandler : IRequestHandler<ChangeRoleStatusCommand, bool>
{
    private readonly IRoleRepository _roleRepository;
    private readonly ISuperAdminGuard _superAdminGuard;

    public ChangeRoleStatusHandler(IRoleRepository roleRepository, ISuperAdminGuard superAdminGuard)
    {
        _roleRepository = roleRepository;
        _superAdminGuard = superAdminGuard;
    }

    public async Task<bool> Handle(ChangeRoleStatusCommand request, CancellationToken cancellationToken)
    {
        var role = await _roleRepository.GetByIdAsync(request.Id, cancellationToken);
        if (role is null)
        {
            return false;
        }

        if (request.IsActive)
        {
            role.Activate();
        }
        else
        {
            var superAdminRoleId = await _superAdminGuard.GetSuperAdminRoleIdAsync(cancellationToken);
            if (superAdminRoleId is not null && role.Id == superAdminRoleId.Value)
            {
                throw new InvalidOperationException("The super-admin role cannot be deactivated.");
            }

            role.Deactivate();
        }

        await _roleRepository.UpdateAsync(role, cancellationToken);
        return true;
    }
}
