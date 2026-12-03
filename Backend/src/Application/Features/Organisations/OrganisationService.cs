using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Organisations;

/// <summary>Issuing banks and merchants. Both are tenants of a fixed type.</summary>
public sealed class OrganisationService
{
    private readonly ITenantRepository _tenants;
    private readonly IUserRepository _users;
    private readonly IAuditLog _audit;
    private readonly MerchantScope _scope;

    public OrganisationService(ITenantRepository tenants, IUserRepository users, IAuditLog audit, MerchantScope scope)
    {
        _tenants = tenants;
        _users = users;
        _audit = audit;
        _scope = scope;
    }

    // ── Issuing banks ──────────────────────────────────────────

    public async Task<IReadOnlyList<IssuingBankResponse>> ListBanksAsync(CancellationToken cancellationToken)
    {
        var banks = await _tenants.GetByTypeAsync(TenantType.Bank, cancellationToken);
        return banks.OrderBy(b => b.Name).Select(ToResponse).ToList();
    }

    public async Task<IssuingBankResponse> CreateBankAsync(Guid actorId, IssuingBankRequest request, CancellationToken cancellationToken)
    {
        await CheckBankIsUniqueAsync(request, exceptId: null, cancellationToken);

        var bank = Tenant.CreateBank(request.Name.Trim(), request.SwiftCode);
        bank.SetActive(request.Status == StatusValues.Active);
        await _tenants.AddAsync(bank, cancellationToken);

        await _audit.WriteAsync(actorId, "issuing_bank.created", "Tenant", bank.Id,
            new { bank.Name, bank.SwiftCode, request.Status }, cancellationToken);
        return ToResponse(bank);
    }

    public async Task<IssuingBankResponse> UpdateBankAsync(Guid actorId, Guid id, IssuingBankRequest request, CancellationToken cancellationToken)
    {
        var bank = await GetOfTypeAsync(id, TenantType.Bank, "Issuing bank", cancellationToken);
        await CheckBankIsUniqueAsync(request, exceptId: id, cancellationToken);

        bank.UpdateBank(request.Name.Trim(), request.SwiftCode);
        bank.SetActive(request.Status == StatusValues.Active);
        await _tenants.UpdateAsync(bank, cancellationToken);

        await _audit.WriteAsync(actorId, "issuing_bank.updated", "Tenant", bank.Id,
            new { bank.Name, bank.SwiftCode, request.Status }, cancellationToken);
        return ToResponse(bank);
    }

    private async Task CheckBankIsUniqueAsync(IssuingBankRequest request, Guid? exceptId, CancellationToken cancellationToken)
    {
        var check = new DuplicateCheck();
        await check.AddIfAsync(_tenants.IsCodeTakenAsync(request.SwiftCode, exceptId, cancellationToken),
            "swiftCode", "A bank with this SWIFT code already exists");
        check.ThrowIfAny();
    }

    // ── Merchants ──────────────────────────────────────────────

    /// <summary>Every merchant for Fintara; a merchant user sees the merchants it onboarded.</summary>
    public async Task<IReadOnlyList<MerchantResponse>> ListMerchantsAsync(Guid callerId, CancellationToken cancellationToken)
    {
        var scope = await _scope.MerchantIdsAsync(await GetCallerAsync(callerId, cancellationToken), cancellationToken);
        var merchants = await _tenants.GetByTypeAsync(TenantType.Merchant, cancellationToken);
        return merchants
            .Where(m => scope is null || scope.Contains(m.Id))
            .OrderBy(m => m.Name)
            .Select(ToMerchantResponse)
            .ToList();
    }

    /// <summary>
    /// Switches an onboarded merchant on or off. New merchants are added and changed through
    /// onboarding; a merchant still being onboarded is made active by approving it.
    /// </summary>
    public async Task<MerchantResponse> SetMerchantActiveAsync(Guid actorId, Guid id, bool active, CancellationToken cancellationToken)
    {
        MerchantScope.EnsureFintara(await GetCallerAsync(actorId, cancellationToken));
        var merchant = await GetOfTypeAsync(id, TenantType.Merchant, "Merchant", cancellationToken);
        if (!IsOnboarded(merchant))
        {
            throw new ConflictException("Finish onboarding and approve this merchant first.");
        }

        merchant.SetActive(active);
        await _tenants.UpdateAsync(merchant, cancellationToken);

        await _audit.WriteAsync(actorId, active ? "merchant.activated" : "merchant.deactivated", "Tenant", merchant.Id,
            new { merchant.Name, merchant.Code }, cancellationToken);
        return ToMerchantResponse(merchant);
    }

    // ── Shared ─────────────────────────────────────────────────

    /// <summary>
    /// Bank and merchant names for dropdowns. A merchant user sees their own merchant and the
    /// merchants it onboarded (their users can be managed there too).
    /// </summary>
    public async Task<OrganisationOptions> ListOptionsAsync(Guid callerId, CancellationToken cancellationToken)
    {
        var caller = await GetCallerAsync(callerId, cancellationToken);
        var scope = caller.Type == UserType.Merchant ? await _scope.UserMerchantIdsAsync(caller, cancellationToken) : null;
        var banks = await _tenants.GetByTypeAsync(TenantType.Bank, cancellationToken);
        // Merchants still being onboarded have no users or transactions yet, so they're left out
        var merchants = (await _tenants.GetByTypeAsync(TenantType.Merchant, cancellationToken))
            .Where(IsOnboarded)
            .Where(m => scope is null || scope.Contains(m.Id));
        static List<OrganisationOption> Options(IEnumerable<Tenant> tenants) =>
            tenants.OrderBy(t => t.Name).Select(t => new OrganisationOption(t.Id, t.Name)).ToList();
        return new OrganisationOptions(Options(banks), Options(merchants));
    }

    private async Task<User> GetCallerAsync(Guid callerId, CancellationToken cancellationToken) =>
        await _users.GetByIdAsync(callerId, cancellationToken)
        ?? throw new ForbiddenAccessException("Unknown user.");

    private async Task<Tenant> GetOfTypeAsync(Guid id, TenantType type, string label, CancellationToken cancellationToken)
    {
        var tenant = await _tenants.GetByIdAsync(id, cancellationToken);
        return tenant is not null && tenant.Type == type
            ? tenant
            : throw new NotFoundException($"{label} not found.");
    }

    private static string StatusOf(Tenant tenant) =>
        tenant.Status == TenantStatus.Active ? StatusValues.Active : StatusValues.Inactive;

    private static IssuingBankResponse ToResponse(Tenant bank) =>
        new(bank.Id, bank.Name, bank.SwiftCode ?? bank.Code, StatusOf(bank));

    private static MerchantResponse ToMerchantResponse(Tenant merchant) =>
        new(merchant.Id, merchant.Name, merchant.Code, merchant.PanNumber ?? "", merchant.PhoneNumber ?? "",
            merchant.Email ?? "", StatusOf(merchant), OnboardingStatusValues.Of(merchant.OnboardingStatus));

    private static bool IsOnboarded(Tenant merchant) =>
        merchant.OnboardingStatus is null or MerchantOnboardingStatus.Active;
}
