using PermissionApp.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence;

public sealed class EfTenantRepository : ITenantRepository
{
    private readonly AppDbContext _dbContext;

    public EfTenantRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddAsync(Tenant tenant, CancellationToken cancellationToken = default)
    {
        await _dbContext.Tenants.AddAsync(tenant, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<Tenant?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _dbContext.Tenants.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<Tenant>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        return await _dbContext.Tenants.ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Tenant>> GetByTypeAsync(TenantType type, CancellationToken cancellationToken = default)
    {
        return await _dbContext.Tenants.Where(t => t.Type == type).ToListAsync(cancellationToken);
    }

    public async Task<bool> IsCodeTakenAsync(string code, Guid? exceptTenantId = null, CancellationToken cancellationToken = default)
    {
        var value = code.Trim().ToLowerInvariant();
        return await _dbContext.Tenants.AnyAsync(
            t => t.Code.ToLower() == value && t.Id != exceptTenantId, cancellationToken);
    }

    public async Task<bool> IsPanTakenAsync(string panNumber, Guid? exceptTenantId = null, CancellationToken cancellationToken = default)
    {
        var value = panNumber.Trim();
        return await _dbContext.Tenants.AnyAsync(
            t => t.PanNumber == value && t.Id != exceptTenantId, cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetSubMerchantIdsAsync(Guid parentMerchantId, CancellationToken cancellationToken = default) =>
        await _dbContext.Tenants
            .Where(t => t.Type == TenantType.Merchant && t.ParentMerchantId == parentMerchantId)
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);

    public async Task UpdateAsync(Tenant tenant, CancellationToken cancellationToken = default)
    {
        // Tenant is already tracked by this DbContext instance (loaded via GetByIdAsync
        // within the same scoped request), so EF Core's change tracker already knows
        // what changed - no explicit Update()/Attach() call needed here.
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Tenant tenant, CancellationToken cancellationToken = default)
    {
        _dbContext.Tenants.Remove(tenant);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
