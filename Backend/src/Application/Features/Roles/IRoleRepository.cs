using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Roles;

public interface IRoleRepository
{
    Task AddAsync(Role role, CancellationToken cancellationToken = default);
    Task<Role?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Role?> GetByCodeAsync(string code, Guid? tenantId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Role>> GetByTenantIdAsync(Guid? tenantId, CancellationToken cancellationToken = default);
    Task UpdateAsync(Role role, CancellationToken cancellationToken = default);
    Task DeleteAsync(Role role, CancellationToken cancellationToken = default);
}
