using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Users;

public interface IUserRoleRepository
{
    Task AddAsync(UserRole userRole, CancellationToken cancellationToken = default);
    Task<UserRole?> GetAsync(Guid userId, Guid? tenantId, Guid roleId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Guid>> GetRoleIdsAsync(Guid userId, Guid tenantId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Guid>> GetSystemRoleIdsAsync(Guid userId, CancellationToken cancellationToken = default);
    Task RemoveAsync(UserRole userRole, CancellationToken cancellationToken = default);
}
