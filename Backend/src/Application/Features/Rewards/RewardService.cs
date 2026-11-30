using Microsoft.Extensions.Logging;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Rewards;

/// <summary>What a bank user sees on the Issue reward page.</summary>
public sealed record RewardCatalogResponse(bool CanIssue, string? Unavailable, IReadOnlyList<RewardProductResponse> Products);

/// <summary>
/// Issuing rewards through the redemption engine, and the record of what was issued.
/// <para>
/// Isolation: the bank is always the caller's own organisation, read from their account in the
/// database. Nothing the browser sends (bank id, role, client id) decides whose rewards or
/// credentials are used. The engine credentials are picked only after that, from the bank's
/// integration, and the secret comes from the server-side secret store.
/// </para>
/// </summary>
public sealed class RewardService(
    IUserRepository users,
    ITenantRepository tenants,
    IRewardStore store,
    IRewardSecretStore secrets,
    IRewardEngineClient engine,
    IAuditLog audit,
    TimeProvider clock,
    ILogger<RewardService> logger)
{
    /// <summary>Sent to the engine as delivery_channel, so its records show where issuances came from.</summary>
    public const string DeliveryChannel = "merchant-dashboard";

    public const int MaxPageSize = 100;

    // ── Catalogue ──────────────────────────────────────────────────────

    /// <summary>The rewards the caller's bank may issue, and whether issuing works right now.</summary>
    public async Task<RewardCatalogResponse> CatalogAsync(Guid callerId, CancellationToken cancellationToken)
    {
        var (_, bank) = await CallerBankAsync(callerId, cancellationToken);
        var products = (await store.GetProductsAsync(bank.Id, cancellationToken))
            .Where(p => p.IsActive)
            .OrderBy(p => p.Name)
            .Select(p => new RewardProductResponse(p.Code, p.Name, p.RequiresMobileNumber))
            .ToList();

        string? unavailable = null;
        try
        {
            await SelectCredentialsAsync(bank, cancellationToken);
        }
        catch (RewardsUnavailableException e)
        {
            unavailable = e.Message;
        }

        return new RewardCatalogResponse(unavailable is null && products.Count > 0, unavailable, products);
    }

    // ── Issue ──────────────────────────────────────────────────────────

    /// <summary>
    /// Issues one reward, at most once per idempotency key. The engine is called once and never
    /// retried here: when no answer comes back the issuance is saved as Unknown, because the
    /// customer may already have been paid.
    /// </summary>
    public async Task<RewardIssuanceResponse> IssueAsync(
        Guid callerId, IssueRewardRequest request, string? correlationId, CancellationToken cancellationToken)
    {
        var (caller, bank) = await CallerBankAsync(callerId, cancellationToken);
        if (caller.Status != UserStatus.Active)
        {
            throw new ForbiddenAccessException("Your account is not active.");
        }

        var mobile = string.IsNullOrWhiteSpace(request.MobileNumber) ? null : request.MobileNumber.Trim();

        // A repeat of an attempt (double click, retry after a lost answer) gets the first result
        var existing = await store.FindIssuanceByKeyAsync(bank.Id, request.IdempotencyKey, cancellationToken);
        if (existing is not null)
        {
            return await RepeatAsync(existing, caller, bank, request, mobile, cancellationToken);
        }

        var product = await store.GetProductAsync(bank.Id, request.ProductCode.Trim(), cancellationToken);
        if (product is null || !product.IsActive)
        {
            throw new FieldErrorsException("productCode", "This reward isn't available for your bank. Choose another.");
        }

        if (product.RequiresMobileNumber && mobile is null)
        {
            throw new FieldErrorsException("mobileNumber", "Enter the customer's mobile number.");
        }

        if (!product.RequiresMobileNumber)
        {
            mobile = null; // vouchers don't need it, so it isn't kept
        }

        var (integration, credentials) = await SelectCredentialsAsync(bank, cancellationToken);

        var issuance = new RewardIssuance(
            bank.Id, caller.Id, request.IdempotencyKey, product, integration.EngineClientId,
            request.CustomerReference, mobile, correlationId);

        // Saved before calling the engine, so a crash mid-call still leaves a Pending record
        if (!await store.TryAddIssuanceAsync(issuance, cancellationToken))
        {
            var raced = await store.FindIssuanceByKeyAsync(bank.Id, request.IdempotencyKey, cancellationToken)
                ?? throw new InvalidOperationException("Issuance key clash, but no issuance found.");
            return await RepeatAsync(raced, caller, bank, request, mobile, cancellationToken);
        }

        // From here on the request may reach the engine: don't stop if the user leaves the page
        await CallEngineAsync(issuance, credentials, product, mobile);
        await store.SaveChangesAsync(CancellationToken.None);

        await audit.WriteAsync(caller.Id, AuditAction(issuance.Status), "RewardIssuance", issuance.Id, new
        {
            bankId = bank.Id,
            productCode = issuance.ProductCode,
            status = issuance.Status.ToString(),
            engineClientId = issuance.EngineClientId,
            engineRequestId = issuance.EngineRequestId,
            correlationId
        }, CancellationToken.None);

        return await ResponseAsync(issuance, bank, cancellationToken);
    }

    private async Task CallEngineAsync(RewardIssuance issuance, EngineCredentials credentials, RewardProduct product, string? mobile)
    {
        var now = () => clock.GetUtcNow().UtcDateTime;
        try
        {
            // customer_ref is our issuance id: the way to find this request in the engine later
            var result = await engine.RedeemAsync(credentials,
                new EngineRedeemRequest(product.Code, mobile, DeliveryChannel, issuance.Id.ToString()));

            // The engine answers 201 for failed redemptions too: only STAT0000 is a success
            if (result.Succeeded)
            {
                issuance.MarkSucceeded(result.RequestId, result.TransactionId, result.Code, result.ExpiresAt,
                    result.Amount, result.Warning, now());
            }
            else
            {
                issuance.MarkFailed(result.Reason ?? "The redemption engine refused this reward.", result.RequestId, now());
            }
        }
        catch (RewardEngineRejectedException e)
        {
            issuance.MarkFailed(RejectionMessage(e), null, now());
        }
        catch (RewardEngineNoAnswerException)
        {
            issuance.MarkUnknown(
                "No answer from the redemption engine. The reward may have been issued: don't issue it again until it has been checked.",
                now());
        }

        logger.LogInformation(
            "Reward issuance {IssuanceId} for bank {BankId} as client {ClientId}: {Status}, engine request {EngineRequestId}, correlation {CorrelationId}",
            issuance.Id, issuance.TenantId, credentials.ClientId, issuance.Status, issuance.EngineRequestId, issuance.CorrelationId);
    }

    private static string RejectionMessage(RewardEngineRejectedException e) => e.StatusCode switch
    {
        401 => "The redemption engine didn't accept this bank's credentials. Nothing was issued. Contact Fintara support.",
        429 => "The redemption engine is busy. Nothing was issued. Try again in a moment.",
        _ => "The redemption engine refused the request. Nothing was issued."
    };

    private static string AuditAction(RewardIssuanceStatus status) => status switch
    {
        RewardIssuanceStatus.Succeeded => "reward.issued",
        RewardIssuanceStatus.Failed => "reward.issue_failed",
        RewardIssuanceStatus.Unknown => "reward.issue_unknown",
        _ => "reward.issue_pending"
    };

    /// <summary>
    /// The same attempt sent again: return what happened the first time. A key reused for a
    /// different reward (or by another user) is refused rather than silently answered.
    /// </summary>
    private async Task<RewardIssuanceResponse> RepeatAsync(
        RewardIssuance existing, User caller, Tenant bank, IssueRewardRequest request, string? mobile, CancellationToken cancellationToken)
    {
        var sameAttempt = existing.UserId == caller.Id
            && string.Equals(existing.ProductCode, request.ProductCode.Trim(), StringComparison.Ordinal)
            && (existing.RecipientMasked is null || existing.RecipientMasked == RewardIssuance.Mask(mobile));
        if (!sameAttempt)
        {
            throw new ConflictException("This request was already used for a different reward. Reload the page and try again.");
        }

        return await ResponseAsync(existing, bank, cancellationToken);
    }

    // ── History ────────────────────────────────────────────────────────

    public async Task<Paged<RewardIssuanceResponse>> SearchAsync(Guid callerId, RewardIssuanceQuery query, CancellationToken cancellationToken)
    {
        var caller = await CallerAsync(callerId, cancellationToken);
        var tenantId = ScopeFor(caller, query.BankId);

        RewardIssuanceStatus? status = Enum.TryParse<RewardIssuanceStatus>(query.Status, ignoreCase: true, out var s) ? s : null;
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);
        var text = string.IsNullOrWhiteSpace(query.Q) ? null : query.Q.Trim();

        var (items, total) = await store.SearchIssuancesAsync(tenantId, status, text, page, pageSize, cancellationToken);
        var banks = await BanksAsync(cancellationToken);
        var names = await UserNamesAsync(items.Select(i => i.UserId), cancellationToken);
        return new Paged<RewardIssuanceResponse>(items.Select(i => Response(i, banks, names)).ToList(), page, pageSize, total);
    }

    /// <summary>One issuance. Another bank's issuance is "not found", never "forbidden".</summary>
    public async Task<RewardIssuanceResponse> GetAsync(Guid callerId, Guid issuanceId, CancellationToken cancellationToken)
    {
        var caller = await CallerAsync(callerId, cancellationToken);
        var tenantId = ScopeFor(caller, requestedBankId: null);
        var issuance = await store.GetIssuanceAsync(issuanceId, cancellationToken);
        if (issuance is null || (tenantId is not null && issuance.TenantId != tenantId))
        {
            throw new NotFoundException("This reward wasn't found.");
        }

        var banks = await BanksAsync(cancellationToken);
        var names = await UserNamesAsync([issuance.UserId], cancellationToken);
        return Response(issuance, banks, names);
    }

    /// <summary>
    /// Whose issuances the caller may see: a bank user only their own bank's, whatever they
    /// ask for; the super admin any bank, or all. Merchant users none.
    /// </summary>
    public static Guid? ScopeFor(User caller, Guid? requestedBankId) => caller.Type switch
    {
        UserType.SuperAdmin => requestedBankId,
        UserType.Bank when caller.OrganisationId is { } bankId => bankId,
        _ => throw new ForbiddenAccessException("Rewards are only available to bank users.")
    };

    // ── Caller, bank and credentials ────────────────────────────────────

    private async Task<User> CallerAsync(Guid callerId, CancellationToken cancellationToken) =>
        await users.GetByIdAsync(callerId, cancellationToken) ?? throw new ForbiddenAccessException("Not signed in.");

    /// <summary>The caller and the bank they belong to, from their account. Only bank users issue rewards.</summary>
    private async Task<(User Caller, Tenant Bank)> CallerBankAsync(Guid callerId, CancellationToken cancellationToken)
    {
        var caller = await CallerAsync(callerId, cancellationToken);
        if (caller.Type != UserType.Bank || caller.OrganisationId is not { } bankId)
        {
            throw new ForbiddenAccessException("Only bank users can issue rewards.");
        }

        var bank = await tenants.GetByIdAsync(bankId, cancellationToken);
        if (bank is null || bank.Type != TenantType.Bank)
        {
            throw new ForbiddenAccessException("Your account isn't linked to a bank.");
        }

        return (caller, bank);
    }

    /// <summary>
    /// The engine credentials for this bank, and only this bank: its own integration and the
    /// secret its reference names in the server-side secret store.
    /// </summary>
    private async Task<(RewardIntegration Integration, EngineCredentials Credentials)> SelectCredentialsAsync(
        Tenant bank, CancellationToken cancellationToken)
    {
        if (bank.Status != TenantStatus.Active)
        {
            throw new RewardsUnavailableException("Your bank is not active, so rewards can't be issued.");
        }

        var integration = await store.GetIntegrationAsync(bank.Id, cancellationToken);
        if (integration is null)
        {
            throw new RewardsUnavailableException("Rewards aren't set up for your bank yet. Contact Fintara support.");
        }

        if (!integration.IsActive)
        {
            throw new RewardsUnavailableException("Reward issuing is turned off for your bank.");
        }

        // Looked up for this bank only: a reference saved for another bank never resolves here,
        // and nothing falls back to another bank's or a default secret
        var secret = await secrets.GetAsync(bank.Id, integration.SecretReference, cancellationToken);
        if (string.IsNullOrEmpty(secret))
        {
            // The reference name is safe to log; the value never is
            logger.LogError("Reward integration for bank {BankId} names secret {SecretReference}, which this server can't read",
                bank.Id, integration.SecretReference);
            throw new RewardsUnavailableException("Rewards can't be issued right now: this bank's set-up is incomplete. Contact Fintara support.");
        }

        return (integration, new EngineCredentials(integration.EngineClientId, secret));
    }

    // ── Responses ──────────────────────────────────────────────────────

    private async Task<RewardIssuanceResponse> ResponseAsync(RewardIssuance issuance, Tenant bank, CancellationToken cancellationToken)
    {
        var names = await UserNamesAsync([issuance.UserId], cancellationToken);
        return Response(issuance, new Dictionary<Guid, string> { [bank.Id] = bank.Name }, names);
    }

    private async Task<Dictionary<Guid, string>> BanksAsync(CancellationToken cancellationToken) =>
        (await tenants.GetByTypeAsync(TenantType.Bank, cancellationToken)).ToDictionary(t => t.Id, t => t.Name);

    private async Task<Dictionary<Guid, string>> UserNamesAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var names = new Dictionary<Guid, string>();
        foreach (var id in ids.Distinct())
        {
            var user = await users.GetByIdAsync(id, cancellationToken);
            names[id] = user is null ? "Unknown user" : $"{user.FirstName} {user.LastName}";
        }

        return names;
    }

    private static RewardIssuanceResponse Response(
        RewardIssuance i, IReadOnlyDictionary<Guid, string> banks, IReadOnlyDictionary<Guid, string> names) =>
        new(
            i.Id,
            i.TenantId,
            banks.GetValueOrDefault(i.TenantId, "Unknown bank"),
            i.ProductCode,
            i.ProductName,
            i.Status.ToString().ToLowerInvariant(),
            i.RecipientMasked,
            i.CustomerReference,
            i.VoucherCode,
            i.VoucherExpiresAt,
            i.Amount,
            i.FailureReason,
            i.Warning,
            i.EngineRequestId,
            i.EngineTransactionId,
            names.GetValueOrDefault(i.UserId, "Unknown user"),
            i.CreatedAt,
            i.CompletedAt);
}
