using MediatR;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Tenants;

public sealed class ChangeTenantStatusHandler : IRequestHandler<ChangeTenantStatusCommand, bool>
{
    private readonly ITenantRepository _tenantRepository;

    public ChangeTenantStatusHandler(ITenantRepository tenantRepository)
    {
        _tenantRepository = tenantRepository;
    }

    public async Task<bool> Handle(ChangeTenantStatusCommand request, CancellationToken cancellationToken)
    {
        var tenant = await _tenantRepository.GetByIdAsync(request.Id, cancellationToken);
        if (tenant is null)
        {
            return false;
        }

        switch (request.NewStatus)
        {
            case TenantStatus.Active:
                tenant.Activate();
                break;
            case TenantStatus.Suspended:
                tenant.Suspend();
                break;
            case TenantStatus.Deactivated:
                tenant.Deactivate();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(request), request.NewStatus, "Unsupported tenant status transition.");
        }

        await _tenantRepository.UpdateAsync(tenant, cancellationToken);
        return true;
    }
}
