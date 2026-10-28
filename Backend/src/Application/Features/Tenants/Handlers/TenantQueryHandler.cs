using MediatR;

namespace PermissionApp.Application.Features.Tenants;

public sealed class TenantQueryHandler :
    IRequestHandler<GetTenantByIdQuery, TenantResponse?>,
    IRequestHandler<ListTenantsQuery, IReadOnlyList<TenantResponse>>
{
    private readonly ITenantRepository _tenantRepository;

    public TenantQueryHandler(ITenantRepository tenantRepository)
    {
        _tenantRepository = tenantRepository;
    }

    public async Task<TenantResponse?> Handle(GetTenantByIdQuery request, CancellationToken cancellationToken)
    {
        var tenant = await _tenantRepository.GetByIdAsync(request.Id, cancellationToken);
        return tenant is null ? null : TenantMapper.ToResponse(tenant);
    }

    public async Task<IReadOnlyList<TenantResponse>> Handle(ListTenantsQuery request, CancellationToken cancellationToken)
    {
        var tenants = await _tenantRepository.GetAllAsync(cancellationToken);
        return tenants.Select(TenantMapper.ToResponse).ToList();
    }
}
