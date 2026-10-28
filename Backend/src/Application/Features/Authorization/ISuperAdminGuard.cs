namespace PermissionApp.Application.Features.Authorization;

public interface ISuperAdminGuard
{
    Task<bool> IsProtectedSuperAdminAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<Guid?> GetSuperAdminRoleIdAsync(CancellationToken cancellationToken = default);
}
