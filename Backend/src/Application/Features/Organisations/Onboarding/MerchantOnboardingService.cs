using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Application.Features.Transactions;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Organisations;

public static class OnboardingStatusValues
{
    public static string Of(MerchantOnboardingStatus? status) => status switch
    {
        MerchantOnboardingStatus.Draft => "draft",
        MerchantOnboardingStatus.Submitted => "submitted",
        _ => "active" // merchants added before onboarding existed
    };
}

/// <summary>
/// Onboards a merchant step by step. Each step is saved to the database as soon as it's
/// filled in ("Save and continue"), so a long form is never lost. The merchant stays inactive,
/// without users, until it's submitted and approved. Fintara onboards any merchant; a merchant
/// onboards its own sub-merchants, and only Fintara approves.
/// </summary>
public sealed class MerchantOnboardingService
{
    private readonly ITenantRepository _tenants;
    private readonly IMerchantOnboardingStore _store;
    private readonly ITransactionSource _transactions;
    private readonly IAuditLog _audit;
    private readonly IUserRepository _users;
    private readonly MerchantScope _scope;

    public MerchantOnboardingService(
        ITenantRepository tenants, IMerchantOnboardingStore store, ITransactionSource transactions, IAuditLog audit,
        IUserRepository users, MerchantScope scope)
    {
        _tenants = tenants;
        _store = store;
        _transactions = transactions;
        _audit = audit;
        _users = users;
        _scope = scope;
    }

    public async Task<MerchantOnboardingResponse> GetAsync(Guid actorId, Guid id, CancellationToken cancellationToken) =>
        await ResponseAsync(await GetScopedMerchantAsync(actorId, id, cancellationToken), cancellationToken);

    // ── Step 1: company ────────────────────────────────────────

    /// <summary>Saves step 1 and creates the merchant as a draft.</summary>
    public async Task<MerchantOnboardingResponse> StartAsync(Guid actorId, MerchantCompanyRequest request, CancellationToken cancellationToken)
    {
        var caller = await GetCallerAsync(actorId, cancellationToken);
        var parentMerchantId = caller.Type switch
        {
            UserType.SuperAdmin => (Guid?)null,
            UserType.Merchant when caller.OrganisationId is { } own => own,
            _ => throw new ForbiddenAccessException("You can't onboard merchants.")
        };
        await CheckCompanyIsUniqueAsync(request, exceptId: null, cancellationToken);

        var merchant = Tenant.StartMerchantOnboarding(
            request.Name.Trim(), request.MerchantCode, request.PanNumber, request.RegistrationNumber.Trim(),
            request.RegistrationDate!.Value, request.PhoneNumber, Email(request.Email), parentMerchantId);
        await _tenants.AddAsync(merchant, cancellationToken);

        await _audit.WriteAsync(actorId, "merchant.onboarding_started", "Tenant", merchant.Id,
            new { merchant.Name, merchant.Code }, cancellationToken);
        return await ResponseAsync(merchant, cancellationToken);
    }

    public async Task<MerchantOnboardingResponse> SaveCompanyAsync(Guid actorId, Guid id, MerchantCompanyRequest request, CancellationToken cancellationToken)
    {
        var merchant = await GetScopedMerchantAsync(actorId, id, cancellationToken);

        // Transactions find their merchant by this code, so changing it would orphan them
        if (merchant.Code != request.MerchantCode
            && await _transactions.HasMerchantActivityAsync(merchant.Code, cancellationToken))
        {
            throw Field("merchantCode", "This code can't change because the merchant already has transactions");
        }
        await CheckCompanyIsUniqueAsync(request, exceptId: id, cancellationToken);

        merchant.UpdateCompanyDetails(
            request.Name.Trim(), request.MerchantCode, request.PanNumber, request.RegistrationNumber.Trim(),
            request.RegistrationDate!.Value, request.PhoneNumber, Email(request.Email));
        await _tenants.UpdateAsync(merchant, cancellationToken);

        await _audit.WriteAsync(actorId, "merchant.company_saved", "Tenant", merchant.Id,
            new { merchant.Name, merchant.Code, merchant.RegistrationNumber }, cancellationToken);
        return await ResponseAsync(merchant, cancellationToken);
    }

    // ── Step 2: shareholders and company documents ─────────────

    public async Task<MerchantOnboardingResponse> SaveShareholdersAsync(Guid actorId, Guid id, ShareholdersRequest request, CancellationToken cancellationToken)
    {
        var merchant = await GetScopedMerchantAsync(actorId, id, cancellationToken);

        var shareholders = request.Shareholders!
            .Select((s, i) => new MerchantShareholder(id, i, s.Name.Trim(), s.SharePercent!.Value, s.PhoneNumber, Email(s.Email)))
            .ToList();
        var documents = new List<MerchantDocument>
        {
            Document(id, MerchantDocumentKind.CompanyRegistration, request.RegistrationCertificate!),
            Document(id, MerchantDocumentKind.PanVat, request.PanVatCertificate!)
        };
        await _store.SaveShareholdersAsync(id, shareholders, documents, cancellationToken);

        await _audit.WriteAsync(actorId, "merchant.shareholders_saved", "Tenant", id,
            new { Shareholders = shareholders.Count, Documents = documents.Select(d => d.FileName) }, cancellationToken);
        return await ResponseAsync(merchant, cancellationToken);
    }

    // ── Step 3: contacts ───────────────────────────────────────

    public async Task<MerchantOnboardingResponse> SaveContactsAsync(Guid actorId, Guid id, ContactsRequest request, CancellationToken cancellationToken)
    {
        var merchant = await GetScopedMerchantAsync(actorId, id, cancellationToken);

        MerchantContact Contact(MerchantContactRole role, ContactInput c) =>
            new(id, role, c.Name.Trim(), c.PhoneNumber, Email(c.Email));
        await _store.SaveContactsAsync(id,
        [
            Contact(MerchantContactRole.Sales, request.Sales!),
            Contact(MerchantContactRole.Operations, request.Operations!),
            Contact(MerchantContactRole.Finance, request.Finance!)
        ], cancellationToken);

        await _audit.WriteAsync(actorId, "merchant.contacts_saved", "Tenant", id, details: null, cancellationToken);
        return await ResponseAsync(merchant, cancellationToken);
    }

    // ── Step 4: branches, outlets and terminals ────────────────

    public async Task<MerchantOnboardingResponse> SaveOutletsAsync(Guid actorId, Guid id, OutletsRequest request, CancellationToken cancellationToken)
    {
        var merchant = await GetScopedMerchantAsync(actorId, id, cancellationToken);

        var tids = request.Branches!.SelectMany(b => b.Outlets ?? []).SelectMany(o => o.Terminals ?? []).ToList();
        var taken = await _store.FindTerminalsUsedElsewhereAsync(id, tids, cancellationToken);
        if (taken.Count > 0)
        {
            throw Field("branches", $"Terminal {string.Join(", ", taken)} already belongs to another merchant");
        }

        var branches = request.Branches!.Select(b => b with
        {
            Name = b.Name.Trim(),
            ContactNumber = b.ContactNumber.Trim(),
            Outlets = (b.Outlets ?? []).Select(o => o with
            {
                Name = o.Name.Trim(),
                ContactNumber = o.ContactNumber.Trim(),
                Terminals = o.Terminals ?? []
            }).ToList()
        }).ToList();
        await _store.SaveOutletsAsync(id, branches, cancellationToken);

        await _audit.WriteAsync(actorId, "merchant.outlets_saved", "Tenant", id, new
        {
            Branches = branches.Count,
            Outlets = branches.Sum(b => b.Outlets!.Count),
            Terminals = tids.Count
        }, cancellationToken);
        return await ResponseAsync(merchant, cancellationToken);
    }

    // ── Step 5: business ───────────────────────────────────────

    public async Task<MerchantOnboardingResponse> SaveBusinessAsync(Guid actorId, Guid id, BusinessRequest request, CancellationToken cancellationToken)
    {
        var merchant = await GetScopedMerchantAsync(actorId, id, cancellationToken);

        merchant.SetBusiness(request.BusinessType, request.BusinessNature);
        await _tenants.UpdateAsync(merchant, cancellationToken);

        await _audit.WriteAsync(actorId, "merchant.business_saved", "Tenant", id,
            new { request.BusinessType, request.BusinessNature }, cancellationToken);
        return await ResponseAsync(merchant, cancellationToken);
    }

    // ── Step 6: settlement accounts ────────────────────────────

    public async Task<MerchantOnboardingResponse> SaveSettlementAsync(Guid actorId, Guid id, SettlementRequest request, CancellationToken cancellationToken)
    {
        var merchant = await GetScopedMerchantAsync(actorId, id, cancellationToken);

        // Fintara checked the accounts when approving, so only Fintara changes them afterwards
        if (IsApproved(merchant))
        {
            MerchantScope.EnsureFintara(await GetCallerAsync(actorId, cancellationToken),
                "Only Fintara can change the settlement accounts of an approved merchant.");
        }

        // Outlet accounts must point at this merchant's own outlets
        var records = await _store.LoadAsync(id, cancellationToken);
        var outletIds = records.Branches.Where(b => b.ParentBranchId is not null).Select(b => b.Id).ToHashSet();
        var outletAccounts = request.OutletAccounts ?? [];
        if (outletAccounts.Any(a => !outletIds.Contains(a.OutletId!.Value)))
        {
            throw Field("outletAccounts", "Select one of this merchant's outlets for each outlet account");
        }

        SettlementAccount Account(AccountInput a, Guid? outletId) => new(
            id, outletId, a.BankName.Trim(), a.AccountName.Trim(), a.AccountNumber.Trim(), a.BankBranch.Trim(),
            a.Cheque!.FileName.Trim(), a.Cheque.ContentType, a.Cheque.SizeBytes!.Value);
        var accounts = new List<SettlementAccount> { Account(request.Company!, null) };
        accounts.AddRange(outletAccounts.Select(a => Account(a, a.OutletId)));
        await _store.SaveSettlementAccountsAsync(id, accounts, cancellationToken);

        await _audit.WriteAsync(actorId, "merchant.settlement_saved", "Tenant", id,
            new { Accounts = accounts.Count }, cancellationToken);
        return await ResponseAsync(merchant, cancellationToken);
    }

    // ── Submit and approve ─────────────────────────────────────

    /// <summary>Every step must be complete. The merchant then waits for approval.</summary>
    public async Task<MerchantOnboardingResponse> SubmitAsync(Guid actorId, Guid id, CancellationToken cancellationToken)
    {
        var merchant = await GetScopedMerchantAsync(actorId, id, cancellationToken);
        if (merchant.OnboardingStatus != MerchantOnboardingStatus.Draft)
        {
            throw new ConflictException("This merchant has already been submitted.");
        }

        var response = await ResponseAsync(merchant, cancellationToken);
        var missing = OnboardingSteps.Required.Except(response.CompletedSteps).ToList();
        if (missing.Count > 0)
        {
            throw new ConflictException($"Finish these steps first: {string.Join(", ", missing)}.");
        }

        merchant.SubmitOnboarding();
        await _tenants.UpdateAsync(merchant, cancellationToken);
        await _audit.WriteAsync(actorId, "merchant.onboarding_submitted", "Tenant", id, details: null, cancellationToken);
        return await ResponseAsync(merchant, cancellationToken);
    }

    /// <summary>Makes a submitted merchant active, so it can have users.</summary>
    public async Task<MerchantOnboardingResponse> ApproveAsync(Guid actorId, Guid id, CancellationToken cancellationToken)
    {
        MerchantScope.EnsureFintara(await GetCallerAsync(actorId, cancellationToken));
        var merchant = await GetMerchantAsync(id, cancellationToken);
        if (merchant.OnboardingStatus != MerchantOnboardingStatus.Submitted)
        {
            throw new ConflictException("Only a submitted merchant can be approved.");
        }

        merchant.ApproveOnboarding();
        await _tenants.UpdateAsync(merchant, cancellationToken);
        await _audit.WriteAsync(actorId, "merchant.onboarding_approved", "Tenant", id, details: null, cancellationToken);
        return await ResponseAsync(merchant, cancellationToken);
    }

    // ── Helpers ────────────────────────────────────────────────

    private async Task CheckCompanyIsUniqueAsync(MerchantCompanyRequest request, Guid? exceptId, CancellationToken cancellationToken)
    {
        var check = new DuplicateCheck();
        await check.AddIfAsync(_tenants.IsCodeTakenAsync(request.MerchantCode, exceptId, cancellationToken),
            "merchantCode", "A merchant with this code already exists");
        await check.AddIfAsync(_tenants.IsPanTakenAsync(request.PanNumber, exceptId, cancellationToken),
            "panNumber", "A merchant with this PAN/VAT number already exists");
        check.ThrowIfAny();
    }

    private async Task<Tenant> GetMerchantAsync(Guid id, CancellationToken cancellationToken)
    {
        var merchant = await _tenants.GetByIdAsync(id, cancellationToken);
        return merchant is not null && merchant.Type == TenantType.Merchant
            ? merchant
            : throw new NotFoundException("Merchant not found.");
    }

    /// <summary>
    /// A merchant the caller may see and edit; anything outside their scope is not found.
    /// Onboarding details stay editable after approval: they are where a merchant's details are
    /// changed ("Edit details" on the Merchants page opens them). Saving keeps the status.
    /// </summary>
    private async Task<Tenant> GetScopedMerchantAsync(Guid actorId, Guid id, CancellationToken cancellationToken)
    {
        var caller = await GetCallerAsync(actorId, cancellationToken);
        await _scope.EnsureCanManageMerchantAsync(caller, id, cancellationToken);
        return await GetMerchantAsync(id, cancellationToken);
    }

    private async Task<User> GetCallerAsync(Guid actorId, CancellationToken cancellationToken) =>
        await _users.GetByIdAsync(actorId, cancellationToken)
        ?? throw new ForbiddenAccessException("Unknown user.");

    /// <summary>Approved, or added before onboarding existed.</summary>
    private static bool IsApproved(Tenant merchant) =>
        merchant.OnboardingStatus is null or MerchantOnboardingStatus.Active;

    private static ConflictException Field(string field, string message) =>
        new(new Dictionary<string, string> { [field] = message });

    private static string Email(string email) => email.Trim().ToLowerInvariant();

    private static MerchantDocument Document(Guid merchantId, MerchantDocumentKind kind, DocumentInput d) =>
        new(merchantId, kind, d.FileName.Trim(), d.ContentType, d.SizeBytes!.Value);

    private static DocumentDetails Details(MerchantDocument d) => new(d.FileName, d.ContentType, d.SizeBytes);

    private async Task<MerchantOnboardingResponse> ResponseAsync(Tenant m, CancellationToken cancellationToken)
    {
        var r = await _store.LoadAsync(m.Id, cancellationToken);

        var company = new MerchantCompanyDetails(
            m.Name, m.Code, m.PanNumber ?? "", m.RegistrationNumber ?? "", m.RegistrationDate, m.PhoneNumber ?? "", m.Email ?? "");

        var registration = r.Documents.FirstOrDefault(d => d.Kind == MerchantDocumentKind.CompanyRegistration);
        var panVat = r.Documents.FirstOrDefault(d => d.Kind == MerchantDocumentKind.PanVat);
        var shareholders = new ShareholdersDetails(
            r.Shareholders.OrderBy(s => s.Position)
                .Select(s => new ShareholderDetails(s.Name, s.SharePercent, s.PhoneNumber, s.Email)).ToList(),
            registration is null ? null : Details(registration),
            panVat is null ? null : Details(panVat));

        ContactDetails? ContactOf(MerchantContactRole role) =>
            r.Contacts.FirstOrDefault(c => c.Role == role) is { } c ? new ContactDetails(c.Name, c.PhoneNumber, c.Email) : null;
        var contacts = new ContactsDetails(
            ContactOf(MerchantContactRole.Sales), ContactOf(MerchantContactRole.Operations), ContactOf(MerchantContactRole.Finance));

        var branches = r.Branches.Where(b => b.ParentBranchId is null).OrderBy(b => b.Position)
            .Select(b => new BranchDetails(b.Id, b.Name, b.ContactNumber ?? "",
                r.Branches.Where(o => o.ParentBranchId == b.Id).OrderBy(o => o.Position)
                    .Select(o => new OutletDetails(o.Id, o.Name, o.ContactNumber ?? "",
                        r.Terminals.Where(t => t.OutletId == o.Id).Select(t => t.Tid).Order().ToList()))
                    .ToList()))
            .ToList();

        var business = m.BusinessType is not null && m.BusinessNature is not null
            ? new BusinessDetails(m.BusinessType, m.BusinessNature)
            : null;

        AccountDetails Account(SettlementAccount a) => new(a.OutletId, a.BankName, a.AccountName, a.AccountNumber, a.BankBranch,
            new DocumentDetails(a.ChequeFileName, a.ChequeContentType, a.ChequeSizeBytes));
        var companyAccount = r.Accounts.FirstOrDefault(a => a.OutletId is null);
        var settlement = new SettlementDetails(
            companyAccount is null ? null : Account(companyAccount),
            r.Accounts.Where(a => a.OutletId is not null).Select(Account).ToList());

        var completed = new List<string>();
        if (m.RegistrationNumber is not null && m.RegistrationDate is not null) completed.Add(OnboardingSteps.Company);
        if (shareholders.Shareholders.Count > 0 && registration is not null && panVat is not null) completed.Add(OnboardingSteps.Shareholders);
        if (contacts is { Sales: not null, Operations: not null, Finance: not null }) completed.Add(OnboardingSteps.Contacts);
        if (branches.Count > 0) completed.Add(OnboardingSteps.Outlets);
        if (business is not null) completed.Add(OnboardingSteps.Business);
        if (companyAccount is not null) completed.Add(OnboardingSteps.Settlement);

        return new MerchantOnboardingResponse(
            m.Id, OnboardingStatusValues.Of(m.OnboardingStatus), completed, company, shareholders, contacts,
            branches, business, settlement);
    }
}
