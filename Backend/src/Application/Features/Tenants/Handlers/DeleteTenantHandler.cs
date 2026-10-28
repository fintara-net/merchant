using MediatR;

namespace PermissionApp.Application.Features.Tenants;

public sealed class DeleteTenantHandler : IRequestHandler<DeleteTenantCommand, bool>
{
    private readonly ITenantRepository _tenantRepository;

    public DeleteTenantHandler(ITenantRepository tenantRepository)
    {
        _tenantRepository = tenantRepository;
    }

    public async Task<bool> Handle(DeleteTenantCommand request, CancellationToken cancellationToken)
    {
        var tenant = await _tenantRepository.GetByIdAsync(request.Id, cancellationToken);
        if (tenant is null)
        {
            return false;
        }

        await _tenantRepository.DeleteAsync(tenant, cancellationToken);
        return true;
    }
}
