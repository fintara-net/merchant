using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Authorization;

/// <summary>
/// Which merchants a caller can touch. Fintara sees every merchant (null); a merchant user sees
/// the merchants it onboarded, and for users also its own merchant. Permissions are checked
/// separately, by [RequirePermission].
/// </summary>
public sealed class MerchantScope(ITenantRepository tenants)
{
    /// <summary>Merchants the caller can see and edit in Merchants: null means all.</summary>
    public async Task<IReadOnlySet<Guid>?> MerchantIdsAsync(User caller, CancellationToken cancellationToken)
    {
        if (caller.Type == UserType.SuperAdmin) return null;
        if (caller.Type != UserType.Merchant || caller.OrganisationId is not { } merchantId) return new HashSet<Guid>();
        return (await tenants.GetSubMerchantIdsAsync(merchantId, cancellationToken)).ToHashSet();
    }

    /// <summary>Merchants whose users the caller can manage: its own and its sub-merchants; null means all.</summary>
    public async Task<IReadOnlySet<Guid>?> UserMerchantIdsAsync(User caller, CancellationToken cancellationToken)
    {
        if (caller.Type == UserType.SuperAdmin) return null;
        if (caller.Type != UserType.Merchant || caller.OrganisationId is not { } merchantId) return new HashSet<Guid>();
        var ids = (await tenants.GetSubMerchantIdsAsync(merchantId, cancellationToken)).ToHashSet();
        ids.Add(merchantId);
        return ids;
    }

    /// <summary>Another merchant's merchant is reported as not found, so nobody learns it exists.</summary>
    public async Task EnsureCanManageMerchantAsync(User caller, Guid merchantId, CancellationToken cancellationToken)
    {
        var ids = await MerchantIdsAsync(caller, cancellationToken);
        if (ids is not null && !ids.Contains(merchantId)) throw new NotFoundException("Merchant not found.");
    }

    /// <summary>Approving, activating and deactivating merchants stay with Fintara.</summary>
    public static void EnsureFintara(
        User caller, string message = "Only Fintara can approve, activate or deactivate merchants.")
    {
        if (caller.Type != UserType.SuperAdmin)
        {
            throw new ForbiddenAccessException(message);
        }
    }
}
