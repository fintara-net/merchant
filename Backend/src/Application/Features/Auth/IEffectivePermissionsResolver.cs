using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Auth;

public interface IEffectivePermissionsResolver
{
    Task<IReadOnlyDictionary<string, PermissionAction>> ResolveAsync(Guid userId, Guid? tenantId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> ResolveRoleCodesAsync(Guid userId, Guid? tenantId, CancellationToken cancellationToken = default);
}