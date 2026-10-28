using MediatR;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Tenants;

public sealed class CreateTenantHandler : IRequestHandler<CreateTenantCommand, Guid>
{
    private readonly ITenantRepository _tenantRepository;

    public CreateTenantHandler(ITenantRepository tenantRepository)
    {
        _tenantRepository = tenantRepository;
    }

    public async Task<Guid> Handle(CreateTenantCommand request, CancellationToken cancellationToken)
    {
        var tenant = new Tenant(request.Name, request.Code, request.Description);
        await _tenantRepository.AddAsync(tenant, cancellationToken);
        return tenant.Id;
    }
}
