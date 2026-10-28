using MediatR;

namespace PermissionApp.Application.Features.Tenants;

public sealed class UpdateTenantHandler : IRequestHandler<UpdateTenantCommand, bool>
{
    private readonly ITenantRepository _tenantRepository;

    public UpdateTenantHandler(ITenantRepository tenantRepository)
    {
        _tenantRepository = tenantRepository;
    }

    public async Task<bool> Handle(UpdateTenantCommand request, CancellationToken cancellationToken)
    {
        var tenant = await _tenantRepository.GetByIdAsync(request.Id, cancellationToken);
        if (tenant is null)
        {
            return false;
        }

        tenant.UpdateDetails(request.Name, request.Code, request.Description);
        await _tenantRepository.UpdateAsync(tenant, cancellationToken);
        return true;
    }
}
