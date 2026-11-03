using Microsoft.AspNetCore.Identity;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Roles;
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
    private readonly IUserTenantRepository _userTenants;
    private readonly IUserRoleRepository _userRoles;
    private readonly IRoleRepository _roles;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly ITransactionRunner _transaction;
    private readonly IAuditLog _audit;

    public OrganisationService(
        ITenantRepository tenants,
        IUserRepository users,
        IUserTenantRepository userTenants,
        IUserRoleRepository userRoles,
        IRoleRepository roles,
        IPasswordHasher<User> passwordHasher,
        ITransactionRunner transaction,
        IAuditLog audit)
    {
        _tenants = tenants;
        _users = users;
        _userTenants = userTenants;
        _userRoles = userRoles;
        _roles = roles;
        _passwordHasher = passwordHasher;
        _transaction = transaction;
        _audit = audit;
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
        var logins = await _users.GetFirstLoginUsernamesAsync(merchants.Select(m => m.Id).ToList(), cancellationToken);
        return merchants
            .OrderBy(m => m.Name)
            .Select(m => ToResponse(m, logins.GetValueOrDefault(m.Id)))
            .ToList();
    }

    /// <summary>Creates the merchant and its first login together: both are saved, or neither is.</summary>
    public async Task<CreatedMerchantResponse> CreateMerchantAsync(Guid actorId, CreateMerchantRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var username = request.Login.Username.Trim();

        var check = new DuplicateCheck();
        await AddMerchantDuplicateChecksAsync(check, request, exceptId: null, cancellationToken);
        await check.AddIfAsync(_users.IsUsernameTakenAsync(username, null, cancellationToken),
            "login.username", "This username is already taken");
        await check.AddIfAsync(_users.IsEmailTakenAsync(email, null, cancellationToken),
            "email", "A user with this email already exists");
        check.ThrowIfAny();

        var merchantRole = await _roles.GetByCodeAsync(DashboardRoles.Merchant, tenantId: null, cancellationToken)
            ?? throw new InvalidOperationException("The merchant role has not been seeded.");
        var temporaryPassword = TemporaryPassword.Generate();

        var merchant = await _transaction.RunAsync(async () =>
        {
            var merchant = Tenant.CreateMerchant(request.Name.Trim(), request.MerchantCode, request.PanNumber, request.PhoneNumber, email);
            merchant.SetActive(request.Status == StatusValues.Active);
            await _tenants.AddAsync(merchant, cancellationToken);

            var login = new User(
                username, email, "pending", request.Login.FirstName.Trim(), request.Login.LastName.Trim(),
                request.PhoneNumber, UserType.Merchant, merchant.Id);
            login.SetTemporaryPassword(_passwordHasher.HashPassword(login, temporaryPassword));
            await _users.AddAsync(login, cancellationToken);
            await _userTenants.AddAsync(new UserTenant(login.Id, merchant.Id, isDefault: true, isActive: true), cancellationToken);
            await _userRoles.AddAsync(new UserRole(login.Id, merchant.Id, merchantRole.Id), cancellationToken);

            await _audit.WriteAsync(actorId, "merchant.created", "Tenant", merchant.Id,
                new { merchant.Name, merchant.Code, merchant.PanNumber, request.Status, LoginUserId = login.Id, LoginUsername = username },
                cancellationToken);
            return merchant;
        }, cancellationToken);

        return new CreatedMerchantResponse(ToResponse(merchant, username), username, temporaryPassword);
    }

    public async Task<MerchantResponse> UpdateMerchantAsync(Guid actorId, Guid id, MerchantRequest request, CancellationToken cancellationToken)
    {
        var merchant = await GetOfTypeAsync(id, TenantType.Merchant, "Merchant", cancellationToken);

        var check = new DuplicateCheck();
        await AddMerchantDuplicateChecksAsync(check, request, exceptId: id, cancellationToken);
        check.ThrowIfAny();

        merchant.UpdateMerchant(request.Name.Trim(), request.MerchantCode, request.PanNumber, request.PhoneNumber, request.Email.Trim().ToLowerInvariant());
        merchant.SetActive(request.Status == StatusValues.Active);
        await _tenants.UpdateAsync(merchant, cancellationToken);

        await _audit.WriteAsync(actorId, "merchant.updated", "Tenant", merchant.Id,
            new { merchant.Name, merchant.Code, merchant.PanNumber, merchant.PhoneNumber, merchant.Email, request.Status }, cancellationToken);

        var logins = await _users.GetFirstLoginUsernamesAsync([merchant.Id], cancellationToken);
        return ToResponse(merchant, logins.GetValueOrDefault(merchant.Id));
    }

    private async Task AddMerchantDuplicateChecksAsync(DuplicateCheck check, IMerchantFields request, Guid? exceptId, CancellationToken cancellationToken)
    {
        await check.AddIfAsync(_tenants.IsCodeTakenAsync(request.MerchantCode, exceptId, cancellationToken),
            "merchantCode", "A merchant with this code already exists");
        await check.AddIfAsync(_tenants.IsPanTakenAsync(request.PanNumber, exceptId, cancellationToken),
            "panNumber", "A merchant with this PAN number already exists");
    }

    // ── Shared ─────────────────────────────────────────────────

    /// <summary>Bank and merchant names for filter dropdowns.</summary>
    public async Task<OrganisationOptions> ListOptionsAsync(CancellationToken cancellationToken)
    {
        var banks = await _tenants.GetByTypeAsync(TenantType.Bank, cancellationToken);
        var merchants = await _tenants.GetByTypeAsync(TenantType.Merchant, cancellationToken);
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

    private static MerchantResponse ToResponse(Tenant merchant, string? loginUsername) =>
        new(merchant.Id, merchant.Name, merchant.Code, merchant.PanNumber ?? "", merchant.PhoneNumber ?? "",
            merchant.Email ?? "", StatusOf(merchant), loginUsername);
}
