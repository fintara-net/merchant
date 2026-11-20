using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Application.Features.Transactions;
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
    private readonly ITransactionSource _transactions;

    public OrganisationService(ITenantRepository tenants, IUserRepository users, IAuditLog audit, ITransactionSource transactions)
    {
        _tenants = tenants;
        _users = users;
        _audit = audit;
        _transactions = transactions;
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

    public async Task<IReadOnlyList<MerchantResponse>> ListMerchantsAsync(CancellationToken cancellationToken)
    {
        var merchants = await _tenants.GetByTypeAsync(TenantType.Merchant, cancellationToken);
        return merchants.OrderBy(m => m.Name).Select(ToMerchantResponse).ToList();
    }

    /// <summary>Adds the merchant only. Its admins and staff are added on the Users page.</summary>
    public async Task<MerchantResponse> CreateMerchantAsync(Guid actorId, MerchantRequest request, CancellationToken cancellationToken)
    {
        var check = new DuplicateCheck();
        await AddMerchantDuplicateChecksAsync(check, request, exceptId: null, cancellationToken);
        check.ThrowIfAny();

        var merchant = Tenant.CreateMerchant(request.Name.Trim(), request.MerchantCode, request.PanNumber, request.PhoneNumber, request.Email.Trim().ToLowerInvariant());
        merchant.SetActive(request.Status == StatusValues.Active);
        await _tenants.AddAsync(merchant, cancellationToken);

        await _audit.WriteAsync(actorId, "merchant.created", "Tenant", merchant.Id,
            new { merchant.Name, merchant.Code, merchant.PanNumber, merchant.PhoneNumber, merchant.Email, request.Status }, cancellationToken);
        return ToMerchantResponse(merchant);
    }

    public async Task<MerchantResponse> UpdateMerchantAsync(Guid actorId, Guid id, MerchantRequest request, CancellationToken cancellationToken)
    {
        var merchant = await GetOfTypeAsync(id, TenantType.Merchant, "Merchant", cancellationToken);

        if (!IsOnboarded(merchant) && request.Status == StatusValues.Active)
        {
            throw new ConflictException(new Dictionary<string, string>
            {
                ["status"] = "Finish onboarding before making this merchant active"
            });
        }

        // Transactions find their merchant by this code, so changing it would orphan them
        if (merchant.Code != request.MerchantCode
            && await _transactions.HasMerchantActivityAsync(merchant.Code, cancellationToken))
        {
            throw new ConflictException(new Dictionary<string, string>
            {
                ["merchantCode"] = "This code can't change because the merchant already has transactions"
            });
        }

        var check = new DuplicateCheck();
        await AddMerchantDuplicateChecksAsync(check, request, exceptId: id, cancellationToken);
        check.ThrowIfAny();

        merchant.UpdateMerchant(request.Name.Trim(), request.MerchantCode, request.PanNumber, request.PhoneNumber, request.Email.Trim().ToLowerInvariant());
        merchant.SetActive(request.Status == StatusValues.Active);
        await _tenants.UpdateAsync(merchant, cancellationToken);

        await _audit.WriteAsync(actorId, "merchant.updated", "Tenant", merchant.Id,
            new { merchant.Name, merchant.Code, merchant.PanNumber, merchant.PhoneNumber, merchant.Email, request.Status }, cancellationToken);
        return ToMerchantResponse(merchant);
    }

    private async Task AddMerchantDuplicateChecksAsync(DuplicateCheck check, IMerchantFields request, Guid? exceptId, CancellationToken cancellationToken)
    {
        await check.AddIfAsync(_tenants.IsCodeTakenAsync(request.MerchantCode, exceptId, cancellationToken),
            "merchantCode", "A merchant with this code already exists");
        await check.AddIfAsync(_tenants.IsPanTakenAsync(request.PanNumber, exceptId, cancellationToken),
            "panNumber", "A merchant with this PAN number already exists");
    }

    // ── Shared ─────────────────────────────────────────────────

    /// <summary>Bank and merchant names for dropdowns. A merchant user only sees their own merchant.</summary>
    public async Task<OrganisationOptions> ListOptionsAsync(Guid callerId, CancellationToken cancellationToken)
    {
        var caller = await _users.GetByIdAsync(callerId, cancellationToken)
            ?? throw new ForbiddenAccessException("Unknown user.");
        var banks = await _tenants.GetByTypeAsync(TenantType.Bank, cancellationToken);
        // Merchants still being onboarded have no users or transactions yet, so they're left out
        var merchants = (await _tenants.GetByTypeAsync(TenantType.Merchant, cancellationToken))
            .Where(IsOnboarded)
            .Where(m => caller.Type != UserType.Merchant || m.Id == caller.OrganisationId);
        static List<OrganisationOption> Options(IEnumerable<Tenant> tenants) =>
            tenants.OrderBy(t => t.Name).Select(t => new OrganisationOption(t.Id, t.Name)).ToList();
        return new OrganisationOptions(Options(banks), Options(merchants));
    }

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
