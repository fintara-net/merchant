using MediatR;
using PermissionApp.Application.Features.Authorization;

namespace PermissionApp.Application.Features.Roles;

public sealed class DeleteRoleHandler : IRequestHandler<DeleteRoleCommand, bool>
{
    private readonly IRoleRepository _roleRepository;
    private readonly ISuperAdminGuard _superAdminGuard;

    public DeleteRoleHandler(IRoleRepository roleRepository, ISuperAdminGuard superAdminGuard)
    {
        _roleRepository = roleRepository;
        _superAdminGuard = superAdminGuard;
    }

    public async Task<bool> Handle(DeleteRoleCommand request, CancellationToken cancellationToken)
    {
        var role = await _roleRepository.GetByIdAsync(request.Id, cancellationToken);
        if (role is null)
        {
            return false;
        }

        var superAdminRoleId = await _superAdminGuard.GetSuperAdminRoleIdAsync(cancellationToken);
        if (superAdminRoleId is not null && role.Id == superAdminRoleId.Value)
        {
            throw new InvalidOperationException("The super-admin role cannot be deleted.");
        }

        await _roleRepository.DeleteAsync(role, cancellationToken);
        return true;
    }
}
