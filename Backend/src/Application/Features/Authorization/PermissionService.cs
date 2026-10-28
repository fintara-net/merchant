using PermissionApp.Application.Features.Auth;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Authorization;

public sealed class PermissionService : IPermissionService
{
    private readonly IEffectivePermissionsResolver _effectivePermissionsResolver;

    public PermissionService(IEffectivePermissionsResolver effectivePermissionsResolver)
    {
        _effectivePermissionsResolver = effectivePermissionsResolver;
    }

    public async Task<bool> HasPermissionAsync(Guid userId, Guid? tenantId, string resource, PermissionAction requiredAction, CancellationToken cancellationToken = default)
    {
        var permissions = await _effectivePermissionsResolver.ResolveAsync(userId, tenantId, cancellationToken);
        return permissions.TryGetValue(resource, out var mask) && mask.Has(requiredAction);
    }
}