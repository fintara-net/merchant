using PermissionApp.Domain.Enums;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Tenants;

public interface ITenantRepository
{
    Task AddAsync(Tenant tenant, CancellationToken cancellationToken = default);

    Task<Tenant?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Tenant>> GetAllAsync(CancellationToken cancellationToken = default);

    Task UpdateAsync(Tenant tenant, CancellationToken cancellationToken = default);

    Task DeleteAsync(Tenant tenant, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Tenant>> GetByTypeAsync(TenantType type, CancellationToken cancellationToken = default);

    /// <summary>Tenant codes (SWIFT codes for banks, merchant codes for merchants) are unique across all tenants, ignoring case.</summary>
    Task<bool> IsCodeTakenAsync(string code, Guid? exceptTenantId = null, CancellationToken cancellationToken = default);

    Task<bool> IsPanTakenAsync(string panNumber, Guid? exceptTenantId = null, CancellationToken cancellationToken = default);

    /// <summary>Merchants this merchant onboarded (direct only).</summary>
    Task<IReadOnlyList<Guid>> GetSubMerchantIdsAsync(Guid parentMerchantId, CancellationToken cancellationToken = default);
}
