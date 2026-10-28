using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Permissions;

public interface IPermissionRepository
{
    Task AddAsync(Permission permission, CancellationToken cancellationToken = default);
    Task<Permission?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Permission>> GetAllAsync(CancellationToken cancellationToken = default);
    Task UpdateAsync(Permission permission, CancellationToken cancellationToken = default);
    Task DeleteAsync(Permission permission, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> GetDistinctModulesAsync(CancellationToken cancellationToken = default);
}
