using MediatR;

namespace PermissionApp.Application.Features.Roles;

public sealed class UpdateRoleHandler : IRequestHandler<UpdateRoleCommand, bool>
{
    private readonly IRoleRepository _roleRepository;

    public UpdateRoleHandler(IRoleRepository roleRepository)
    {
        _roleRepository = roleRepository;
    }

    public async Task<bool> Handle(UpdateRoleCommand request, CancellationToken cancellationToken)
    {
        var role = await _roleRepository.GetByIdAsync(request.Id, cancellationToken);
        if (role is null)
        {
            return false;
        }

        role.UpdateDetails(request.Name, request.Description);
        await _roleRepository.UpdateAsync(role, cancellationToken);
        return true;
    }
}
