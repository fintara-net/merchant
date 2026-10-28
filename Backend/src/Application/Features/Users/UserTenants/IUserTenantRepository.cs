using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Users;

public interface IUserTenantRepository
{
    Task AddAsync(UserTenant userTenant, CancellationToken cancellationToken = default);
    Task<UserTenant?> GetAsync(Guid userId, Guid tenantId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Guid>> GetTenantIdsAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Guid>> GetUserIdsAsync(Guid tenantId, CancellationToken cancellationToken = default);
    Task<Guid?> GetDefaultTenantIdAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<UserTenant?> GetDefaultAsync(Guid userId, CancellationToken cancellationToken = default);
    Task RemoveAsync(UserTenant userTenant, CancellationToken cancellationToken = default);
    Task UpdateAsync(UserTenant userTenant, CancellationToken cancellationToken = default);
}
