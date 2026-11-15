using PermissionApp.Application.Features.Tenants;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Authentication;

/// <summary>
/// Decides whether a user may hold a session: the account must be active, and so must the
/// organisation (tenant) and the user's membership in it. Used by login and refresh.
/// </summary>
public sealed class AccountAccess
{
    private readonly ITenantRepository _tenantRepository;
    private readonly IUserTenantRepository _userTenantRepository;

    public AccountAccess(ITenantRepository tenantRepository, IUserTenantRepository userTenantRepository)
    {
        _tenantRepository = tenantRepository;
        _userTenantRepository = userTenantRepository;
    }

    public async Task<bool> CanSignInAsync(User user, Guid? tenantId, CancellationToken cancellationToken)
    {
        if (user.Status != UserStatus.Active)
        {
            return false;
        }

        if (tenantId is null)
        {
            return true;
        }

        var membership = await _userTenantRepository.GetAsync(user.Id, tenantId.Value, cancellationToken);
        if (membership is null || !membership.IsActive)
        {
            return false;
        }

        var tenant = await _tenantRepository.GetByIdAsync(tenantId.Value, cancellationToken);
        return tenant is not null && tenant.Status == TenantStatus.Active;
    }
}
