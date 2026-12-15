using PermissionApp.Application.Features.Branches;
using PermissionApp.Application.Features.Lending.Gateway;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Lending.Applications;

/// <summary>Who sold the loan, as the gateway and the bank know them: the merchant code and the outlet code. No terminal yet.</summary>
public sealed class SaleMerchant(ITenantRepository tenants, IBranchRepository branches)
{
    public const string FintaraMid = "FINTARA";

    public async Task<GatewayMerchant> OfAsync(LoanApplication application, CancellationToken cancellationToken)
    {
        var merchant = application.MerchantId is { } merchantId ? await tenants.GetByIdAsync(merchantId, cancellationToken) : null;
        if (merchant is null) return new GatewayMerchant(FintaraMid, FintaraMid, "Fintara", null);

        var outlet = application.OutletId is { } outletId ? await branches.GetByIdAsync(outletId, cancellationToken) : null;
        return new GatewayMerchant(merchant.Code, outlet?.Code ?? merchant.Code, merchant.Name, null);
    }
}
