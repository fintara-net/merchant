using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Authorization;

public interface IPermissionService
{
    Task<bool> HasPermissionAsync(Guid userId, Guid? tenantId, string resource, PermissionAction requiredAction, CancellationToken cancellationToken = default);
}