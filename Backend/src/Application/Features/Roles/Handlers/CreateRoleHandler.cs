using MediatR;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Roles;

public sealed class CreateRoleHandler : IRequestHandler<CreateRoleCommand, Guid>
{
    private readonly IRoleRepository _roleRepository;

    public CreateRoleHandler(IRoleRepository roleRepository)
    {
        _roleRepository = roleRepository;
    }

    public async Task<Guid> Handle(CreateRoleCommand request, CancellationToken cancellationToken)
    {
        var role = new Role(request.TenantId, request.Name, request.Code, request.Description, request.IsSystemRole, isActive: true);
        await _roleRepository.AddAsync(role, cancellationToken);
        return role.Id;
    }
}
