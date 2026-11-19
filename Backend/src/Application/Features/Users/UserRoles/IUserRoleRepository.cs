using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Users;

/// <summary>The role a user holds, for showing on the Users page.</summary>
public sealed record AssignedRole(string Code, string Name);

public interface IUserRoleRepository
{
    Task AddAsync(UserRole userRole, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UserRole>> GetByUserAsync(Guid userId, Guid? tenantId, CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<Guid, AssignedRole>> GetAssignedRolesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default);
    /// <summary>How many users hold each role, keyed by role id. Roles nobody holds are left out.</summary>
    Task<IReadOnlyDictionary<Guid, int>> GetUserCountsByRoleAsync(CancellationToken cancellationToken = default);
    Task<UserRole?> GetAsync(Guid userId, Guid? tenantId, Guid roleId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Guid>> GetRoleIdsAsync(Guid userId, Guid tenantId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Guid>> GetSystemRoleIdsAsync(Guid userId, CancellationToken cancellationToken = default);
    Task RemoveAsync(UserRole userRole, CancellationToken cancellationToken = default);
}
