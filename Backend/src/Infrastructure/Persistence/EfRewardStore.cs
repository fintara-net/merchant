using Microsoft.EntityFrameworkCore;
using Npgsql;
using PermissionApp.Application.Features.Rewards;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Infrastructure.Persistence;

public sealed class EfRewardStore(AppDbContext db) : IRewardStore
{
    public Task<RewardIntegration?> GetIntegrationAsync(Guid tenantId, CancellationToken cancellationToken) =>
        db.RewardIntegrations.FirstOrDefaultAsync(i => i.TenantId == tenantId, cancellationToken);

    public Task<bool> IsClientIdUsedByAnotherBankAsync(string engineClientId, Guid tenantId, CancellationToken cancellationToken) =>
        db.RewardIntegrations.AnyAsync(i => i.EngineClientId == engineClientId && i.TenantId != tenantId, cancellationToken);

    public async Task<IReadOnlyList<RewardProduct>> GetProductsAsync(Guid tenantId, CancellationToken cancellationToken) =>
        await db.RewardProducts.Where(p => p.TenantId == tenantId).ToListAsync(cancellationToken);

    public Task<RewardProduct?> GetProductAsync(Guid tenantId, string code, CancellationToken cancellationToken) =>
        db.RewardProducts.FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Code == code, cancellationToken);

    public Task AddIntegrationAsync(RewardIntegration integration, CancellationToken cancellationToken)
    {
        db.RewardIntegrations.Add(integration);
        return Task.CompletedTask;
    }

    public Task AddProductAsync(RewardProduct product, CancellationToken cancellationToken)
    {
        db.RewardProducts.Add(product);
        return Task.CompletedTask;
    }

    public Task<RewardIssuance?> FindIssuanceByKeyAsync(Guid tenantId, Guid idempotencyKey, CancellationToken cancellationToken) =>
        db.RewardIssuances.FirstOrDefaultAsync(i => i.TenantId == tenantId && i.IdempotencyKey == idempotencyKey, cancellationToken);

    public Task<RewardIssuance?> GetIssuanceAsync(Guid id, CancellationToken cancellationToken) =>
        db.RewardIssuances.FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

    public async Task<bool> TryAddIssuanceAsync(RewardIssuance issuance, CancellationToken cancellationToken)
    {
        db.RewardIssuances.Add(issuance);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Another request with the same bank and key got there first
            db.Entry(issuance).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<(IReadOnlyList<RewardIssuance> Items, int Total)> SearchIssuancesAsync(
        Guid? tenantId, RewardIssuanceStatus? status, string? text, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = db.RewardIssuances.AsNoTracking();
        if (tenantId is not null)
        {
            query = query.Where(i => i.TenantId == tenantId);
        }

        if (status is not null)
        {
            query = query.Where(i => i.Status == status);
        }

        if (text is not null && Guid.TryParse(text, out var issuanceId))
        {
            // The issuance id is the customer_ref the engine holds: the reconciliation key
            query = query.Where(i => i.Id == issuanceId);
        }
        else if (text is not null)
        {
            var pattern = $"%{EscapeLike(text)}%";
            query = query.Where(i =>
                EF.Functions.ILike(i.ProductCode, pattern, "\\")
                || EF.Functions.ILike(i.ProductName, pattern, "\\")
                || (i.CustomerReference != null && EF.Functions.ILike(i.CustomerReference, pattern, "\\"))
                || (i.EngineRequestId != null && EF.Functions.ILike(i.EngineRequestId, pattern, "\\"))
                || (i.RecipientMasked != null && EF.Functions.ILike(i.RecipientMasked, pattern, "\\")));
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(i => i.CreatedAt)
            .ThenByDescending(i => i.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    private static string EscapeLike(string text) =>
        text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
