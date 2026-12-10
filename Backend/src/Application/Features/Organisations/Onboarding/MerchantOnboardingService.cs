using Microsoft.Extensions.Logging;
using PermissionApp.Application.Common;
using PermissionApp.Application.Common.Storage;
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
/// <para>
/// Files (company papers and cheque copies) are uploaded as soon as they're picked, to private
/// storage, and attached when their step is saved; files replaced or dropped by a save are
/// deleted once it's committed. They're read only through the API, never at a public address.
/// </para>
/// </summary>
public sealed class MerchantOnboardingService
{
    private readonly ITenantRepository _tenants;
    private readonly IMerchantOnboardingStore _store;
    private readonly ITransactionSource _transactions;
    private readonly IAuditLog _audit;
    private readonly IUserRepository _users;
    private readonly MerchantScope _scope;
    private readonly IFileStorage _files;
    private readonly TimeProvider _time;
    private readonly ILogger<MerchantOnboardingService> _logger;

    public MerchantOnboardingService(
        ITenantRepository tenants, IMerchantOnboardingStore store, ITransactionSource transactions, IAuditLog audit,
        IUserRepository users, MerchantScope scope, IFileStorage files, TimeProvider time,
        ILogger<MerchantOnboardingService> logger)
    {
        _tenants = tenants;
        _store = store;
        _transactions = transactions;
        _audit = audit;
        _users = users;
        _scope = scope;
        _files = files;
        _time = time;
        _logger = logger;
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

        var records = await _store.LoadAsync(id, cancellationToken);
        var slots = new FileSlot[]
        {
            new("registrationCertificate", request.RegistrationCertificate!, MerchantFileKind.CompanyRegistration, OnboardingRules.AttachRegistration),
            new("panVatCertificate", request.PanVatCertificate!, MerchantFileKind.PanVat, OnboardingRules.AttachPanVat)
        };
        var uploads = await UploadsForAsync(id, slots, cancellationToken);
        var missing = new Dictionary<string, string>();
        var documents = new List<MerchantDocument>();
        foreach (var slot in slots)
        {
            var kind = slot.Kind == MerchantFileKind.PanVat ? MerchantDocumentKind.PanVat : MerchantDocumentKind.CompanyRegistration;
            if (slot.Input.UploadId is { } uploadId)
            {
                var u = uploads[uploadId];
                documents.Add(new MerchantDocument(id, kind, u.FileName, u.ContentType, u.SizeBytes, u.StorageKey));
            }
            else if (records.Documents.FirstOrDefault(d => d.Kind == kind && d.StorageKey is not null) is { } kept)
            {
                documents.Add(new MerchantDocument(id, kind, kept.FileName, kept.ContentType, kept.SizeBytes, kept.StorageKey!));
            }
            else
            {
                missing[slot.Field] = slot.MissingMessage;
            }
        }
        if (missing.Count > 0) throw new ConflictException(missing);

        await _store.SaveShareholdersAsync(id, shareholders, documents, uploads.Values.ToList(), cancellationToken);
        await DeleteDroppedAsync(records.Documents.Select(d => d.StorageKey), documents.Select(d => d.StorageKey));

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
        // An outlet that goes takes its account, and that account's cheque copy, with it
        var droppedCheques = await _store.SaveOutletsAsync(id, branches, cancellationToken);
        await DeleteDroppedAsync(droppedCheques, []);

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

        // Each account's cheque copy: a new upload, or the one this account (company, or the same
        // outlet) already had
        var inputs = new List<(AccountInput Input, Guid? OutletId, FileSlot Slot)>
        {
            (request.Company!, null, new FileSlot("company.cheque", request.Company!.Cheque!, MerchantFileKind.Cheque, OnboardingRules.AttachCheque))
        };
        inputs.AddRange(outletAccounts.Select((a, i) =>
            (a, a.OutletId, new FileSlot($"outletAccounts.{i}.cheque", a.Cheque!, MerchantFileKind.Cheque, OnboardingRules.AttachCheque))));
        var uploads = await UploadsForAsync(id, inputs.Select(x => x.Slot).ToList(), cancellationToken);

        var missing = new Dictionary<string, string>();
        var accounts = new List<SettlementAccount>();
        foreach (var (a, outletId, slot) in inputs)
        {
            (string Name, string Type, long Size, string Key)? cheque = slot.Input.UploadId is { } uploadId
                ? (uploads[uploadId].FileName, uploads[uploadId].ContentType, uploads[uploadId].SizeBytes, uploads[uploadId].StorageKey)
                : records.Accounts.FirstOrDefault(x => x.OutletId == outletId && x.ChequeStorageKey is not null) is { } kept
                    ? (kept.ChequeFileName, kept.ChequeContentType, kept.ChequeSizeBytes, kept.ChequeStorageKey!)
                    : null;
            if (cheque is not { } c)
            {
                missing[slot.Field] = slot.MissingMessage;
                continue;
            }
            accounts.Add(new SettlementAccount(
                id, outletId, a.BankName.Trim(), a.AccountName.Trim(), a.AccountNumber.Trim(), a.BankBranch.Trim(),
                c.Name, c.Type, c.Size, c.Key));
        }
        if (missing.Count > 0) throw new ConflictException(missing);

        await _store.SaveSettlementAccountsAsync(id, accounts, uploads.Values.ToList(), cancellationToken);
        await DeleteDroppedAsync(records.Accounts.Select(a => a.ChequeStorageKey), accounts.Select(a => a.ChequeStorageKey));

        await _audit.WriteAsync(actorId, "merchant.settlement_saved", "Tenant", id,
            new { Accounts = accounts.Count }, cancellationToken);
        return await ResponseAsync(merchant, cancellationToken);
    }

    // ── Files ──────────────────────────────────────────────────

    /// <summary>
    /// Saves a picked file to private storage, to be attached when its step is saved. "kind" is
    /// registration, pan-vat or cheque. A PDF, JPG or PNG up to 5 MB, recognised from its bytes.
    /// </summary>
    public async Task<MerchantUploadResponse> UploadAsync(
        Guid actorId, Guid id, string? kind, IncomingFile? file, CancellationToken cancellationToken)
    {
        var fileKind = kind switch
        {
            "registration" => MerchantFileKind.CompanyRegistration,
            "pan-vat" => MerchantFileKind.PanVat,
            "cheque" => MerchantFileKind.Cheque,
            _ => throw new FieldErrorsException("kind", "Say which document this is: registration, pan-vat or cheque.")
        };
        var merchant = await GetScopedMerchantAsync(actorId, id, cancellationToken);
        // The same rule as saving the accounts: only Fintara changes an approved merchant's
        if (fileKind == MerchantFileKind.Cheque && IsApproved(merchant))
        {
            MerchantScope.EnsureFintara(await GetCallerAsync(actorId, cancellationToken),
                "Only Fintara can change the settlement accounts of an approved merchant.");
        }

        var (bytes, format, name) = await ReadDocumentAsync(file, cancellationToken);
        var key = StorageKeys.MerchantDocument(id, format.Extension);
        using (var content = new MemoryStream(bytes))
        {
            await _files.SaveAsync(key, content, format.ContentType, cancellationToken);
        }

        var upload = new MerchantUpload(id, fileKind, key, name, format.ContentType, bytes.Length, actorId, _time.GetUtcNow().UtcDateTime);
        try
        {
            await _store.AddUploadAsync(upload, cancellationToken);
        }
        catch
        {
            await DeleteDroppedAsync([key], []);
            throw;
        }

        await _audit.WriteAsync(actorId, "merchant.file_uploaded", "Tenant", id,
            new { Kind = kind, upload.FileName, upload.SizeBytes }, cancellationToken);
        return new MerchantUploadResponse(upload.Id, upload.FileName, upload.ContentType, upload.SizeBytes);
    }

    /// <summary>
    /// A saved document: "registration", "pan-vat", or "cheque" (the company account's, or the
    /// outlet's when <paramref name="outletId"/> is given). Only for merchants in the caller's scope.
    /// </summary>
    public async Task<StoredFile> DownloadAsync(
        Guid actorId, Guid id, string document, Guid? outletId, CancellationToken cancellationToken)
    {
        await GetScopedMerchantAsync(actorId, id, cancellationToken);
        var records = await _store.LoadAsync(id, cancellationToken);

        (string? Key, string Name, string Type) DocumentOf(MerchantDocumentKind kind) =>
            records.Documents.FirstOrDefault(d => d.Kind == kind) is { } d ? (d.StorageKey, d.FileName, d.ContentType) : default;
        var (key, name, type) = document switch
        {
            "registration" when outletId is null => DocumentOf(MerchantDocumentKind.CompanyRegistration),
            "pan-vat" when outletId is null => DocumentOf(MerchantDocumentKind.PanVat),
            "cheque" => records.Accounts.FirstOrDefault(a => a.OutletId == outletId) is { } a
                ? (a.ChequeStorageKey, a.ChequeFileName, a.ChequeContentType)
                : default,
            _ => default
        };

        var content = key is null ? null : await _files.OpenReadAsync(key, cancellationToken);
        return content is null
            ? throw new NotFoundException("This document hasn't been uploaded.")
            : new StoredFile(content, type, name);
    }

    private sealed record FileSlot(string Field, DocumentInput Input, MerchantFileKind Kind, string MissingMessage);

    /// <summary>
    /// The uploads a step names, by id: each must be this merchant's, for this kind of document,
    /// and used only once in the step. A missing one has expired (or was never this merchant's).
    /// </summary>
    private async Task<Dictionary<Guid, MerchantUpload>> UploadsForAsync(
        Guid merchantId, IReadOnlyList<FileSlot> slots, CancellationToken cancellationToken)
    {
        var named = slots.Where(s => s.Input.UploadId is not null).ToList();
        var errors = new Dictionary<string, string>();
        foreach (var again in named.GroupBy(s => s.Input.UploadId).SelectMany(g => g.Skip(1)))
        {
            errors[again.Field] = "This file is already used above. Choose the file again for this one.";
        }

        var found = (await _store.GetUploadsAsync(merchantId, named.Select(s => s.Input.UploadId!.Value).Distinct().ToList(), cancellationToken))
            .ToDictionary(u => u.Id);
        foreach (var slot in named)
        {
            if (!found.TryGetValue(slot.Input.UploadId!.Value, out var upload) || upload.Kind != slot.Kind)
            {
                errors.TryAdd(slot.Field, "This upload has expired. Choose the file again.");
            }
        }
        if (errors.Count > 0) throw new ConflictException(errors);
        return found;
    }

    /// <summary>A PDF, JPG or PNG up to 5 MB, recognised from its first bytes; the name is only kept for display.</summary>
    private static async Task<(byte[] Bytes, ImageFormat Format, string Name)> ReadDocumentAsync(
        IncomingFile? file, CancellationToken cancellationToken)
    {
        const string field = "file";
        if (file is null || file.Length <= 0) throw new FieldErrorsException(field, "Choose a file.");
        if (file.Length > OnboardingRules.MaxDocumentBytes) throw new FieldErrorsException(field, "Choose a file under 5 MB.");
        using var buffer = new MemoryStream();
        await file.Content.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length == 0) throw new FieldErrorsException(field, "Choose a file.");
        if (buffer.Length > OnboardingRules.MaxDocumentBytes) throw new FieldErrorsException(field, "Choose a file under 5 MB.");
        var bytes = buffer.ToArray();
        var format = DocumentFormat.Detect(bytes.AsSpan(0, Math.Min(bytes.Length, 16)))
            ?? throw new FieldErrorsException(field, "Use a PDF, JPG or PNG file.");

        var name = Path.GetFileName(file.FileName.Replace('\\', '/')).Trim();
        if (name.Length == 0) name = $"document.{format.Extension}";
        if (name.Length > 255)
        {
            // Keep the end (the extension), without starting on the second half of an emoji
            var start = name.Length - 255;
            if (char.IsLowSurrogate(name[start])) start++;
            name = name[start..];
        }
        return (bytes, format, name);
    }

    /// <summary>
    /// Deletes the stored files a save no longer uses, after it's committed. A file that can't be
    /// deleted is only logged: the save stands, and the file is just left over.
    /// </summary>
    private async Task DeleteDroppedAsync(IEnumerable<string?> before, IEnumerable<string?> after)
    {
        var kept = after.OfType<string>().ToHashSet();
        foreach (var key in before.OfType<string>().Distinct().Where(k => !kept.Contains(k)))
        {
            try
            {
                await _files.DeleteAsync(key, CancellationToken.None);
            }
            catch (Exception e)
            {
                _logger.LogWarning(e, "Couldn't delete the replaced merchant file {Key}", key);
            }
        }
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

    private static DocumentDetails Details(MerchantDocument d) => new(d.FileName, d.ContentType, d.SizeBytes, d.StorageKey is not null);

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
            new DocumentDetails(a.ChequeFileName, a.ChequeContentType, a.ChequeSizeBytes, a.ChequeStorageKey is not null));
        var companyAccount = r.Accounts.FirstOrDefault(a => a.OutletId is null);
        var settlement = new SettlementDetails(
            companyAccount is null ? null : Account(companyAccount),
            r.Accounts.Where(a => a.OutletId is not null).Select(Account).ToList());

        var completed = new List<string>();
        if (m.RegistrationNumber is not null && m.RegistrationDate is not null) completed.Add(OnboardingSteps.Company);
        // A document saved before files were stored counts as missing
        if (shareholders.Shareholders.Count > 0 && registration?.StorageKey is not null && panVat?.StorageKey is not null)
        {
            completed.Add(OnboardingSteps.Shareholders);
        }
        if (contacts is { Sales: not null, Operations: not null, Finance: not null }) completed.Add(OnboardingSteps.Contacts);
        if (branches.Count > 0) completed.Add(OnboardingSteps.Outlets);
        if (business is not null) completed.Add(OnboardingSteps.Business);
        if (companyAccount is not null && r.Accounts.All(a => a.ChequeStorageKey is not null)) completed.Add(OnboardingSteps.Settlement);

        return new MerchantOnboardingResponse(
            m.Id, OnboardingStatusValues.Of(m.OnboardingStatus), completed, company, shareholders, contacts,
            branches, business, settlement);
    }
}
