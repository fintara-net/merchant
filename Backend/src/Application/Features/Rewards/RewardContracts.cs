using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Rewards;

// ── What the dashboard sends and gets back ───────────────────────────

/// <summary>
/// Issue one reward. <paramref name="IdempotencyKey"/> is made by the dashboard once per attempt:
/// sending the same key again returns the first result instead of issuing twice. Field names
/// match the dashboard's form.
/// </summary>
public sealed record IssueRewardRequest(
    Guid IdempotencyKey,
    string ProductCode,
    string? MobileNumber,
    string? CustomerReference);

public sealed record RewardProductResponse(string Code, string Name, bool RequiresMobileNumber);

/// <summary>One issuance as the dashboard shows it. Never carries the full mobile number.</summary>
public sealed record RewardIssuanceResponse(
    Guid Id,
    Guid BankId,
    string BankName,
    string ProductCode,
    string ProductName,
    string Status,
    string? MobileNumber,
    string? CustomerReference,
    string? VoucherCode,
    DateTime? VoucherExpiresAt,
    decimal? Amount,
    string? FailureReason,
    string? Warning,
    string? EngineRequestId,
    string? EngineTransactionId,
    string IssuedBy,
    DateTime CreatedAt,
    DateTime? CompletedAt);

public sealed record RewardIssuanceQuery(
    string? Status,
    Guid? BankId,
    string? Q,
    int Page = 1,
    int PageSize = 25);

// ── Super admin: a bank's integration ─────────────────────────────────

public sealed record RewardProductInput(string Code, string Name, bool RequiresMobileNumber, bool IsActive);

/// <summary>
/// The engine client a bank signs as, and the name of its secret in server configuration. The
/// secret itself is never sent to or from the dashboard.
/// </summary>
public sealed record SaveRewardIntegrationRequest(
    string EngineClientId,
    string SecretReference,
    bool IsActive,
    IReadOnlyList<RewardProductInput> Products);

public sealed record RewardIntegrationResponse(
    Guid BankId,
    string BankName,
    bool Configured,
    string? EngineClientId,
    string? SecretReference,
    // Whether this server has a value for the secret reference (never the value itself)
    bool SecretAvailable,
    bool IsActive,
    IReadOnlyList<RewardProductAdminResponse> Products);

public sealed record RewardProductAdminResponse(string Code, string Name, bool RequiresMobileNumber, bool IsActive);

// ── The engine ───────────────────────────────────────────────────────

/// <summary>A bank's engine credentials, resolved server-side for one request. Never logged.</summary>
public sealed record EngineCredentials(string ClientId, string Secret)
{
    // Keep the secret out of logs and exception messages that print records
    public override string ToString() => $"EngineCredentials {{ ClientId = {ClientId} }}";
}

/// <summary>Body of POST /api/v1/redeem, as the engine names the fields.</summary>
public sealed record EngineRedeemRequest(
    string ProductCode,
    string? RecipientNumber,
    string DeliveryChannel,
    string CustomerRef);

/// <summary>
/// The engine processed the request (HTTP 201). <see cref="Succeeded"/> is false for STAT0002,
/// which the engine also returns with 201.
/// </summary>
public sealed record EngineRedeemResult(
    bool Succeeded,
    string? Status,
    string? RequestId,
    string? Code,
    DateTime? ExpiresAt,
    string? TransactionId,
    decimal? Amount,
    string? Reason,
    string? Warning);

/// <summary>Calls the redemption engine's partner (HMAC) API.</summary>
public interface IRewardEngineClient
{
    /// <summary>
    /// POST /api/v1/redeem, signed with <paramref name="credentials"/>. Not cancellable once
    /// sent. Throws <see cref="RewardEngineRejectedException"/> when the engine refuses the
    /// request without processing it, and <see cref="RewardEngineNoAnswerException"/> when the
    /// outcome is unknown.
    /// </summary>
    Task<EngineRedeemResult> RedeemAsync(EngineCredentials credentials, EngineRedeemRequest request);
}

/// <summary>Looks up engine secrets in server-side configuration by reference name.</summary>
public interface IRewardSecretStore
{
    /// <summary>The secret for <paramref name="reference"/>, or null when this server has none.</summary>
    string? GetSecret(string reference);
}

/// <summary>Storage for reward integrations, products and issuances.</summary>
public interface IRewardStore
{
    Task<RewardIntegration?> GetIntegrationAsync(Guid tenantId, CancellationToken cancellationToken);
    Task<bool> IsClientIdUsedByAnotherBankAsync(string engineClientId, Guid tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RewardProduct>> GetProductsAsync(Guid tenantId, CancellationToken cancellationToken);
    Task<RewardProduct?> GetProductAsync(Guid tenantId, string code, CancellationToken cancellationToken);
    Task AddIntegrationAsync(RewardIntegration integration, CancellationToken cancellationToken);
    Task AddProductAsync(RewardProduct product, CancellationToken cancellationToken);

    Task<RewardIssuance?> FindIssuanceByKeyAsync(Guid tenantId, Guid idempotencyKey, CancellationToken cancellationToken);
    Task<RewardIssuance?> GetIssuanceAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Saves a new issuance. Returns false, saving nothing, when another request already saved
    /// one with the same bank and idempotency key (a double click that raced this one).
    /// </summary>
    Task<bool> TryAddIssuanceAsync(RewardIssuance issuance, CancellationToken cancellationToken);

    /// <summary>
    /// Issuances newest first. <paramref name="tenantId"/> null means every bank (super admin
    /// only); the service decides it from the caller, never from the request.
    /// </summary>
    Task<(IReadOnlyList<RewardIssuance> Items, int Total)> SearchIssuancesAsync(
        Guid? tenantId, RewardIssuanceStatus? status, string? text, int page, int pageSize, CancellationToken cancellationToken);

    /// <summary>Writes pending changes to tracked entities.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

// ── Errors ───────────────────────────────────────────────────────────

/// <summary>Rewards can't be issued for this bank right now (not set up, turned off, secret missing).</summary>
public sealed class RewardsUnavailableException(string message) : Exception(message);

/// <summary>
/// The engine refused the request before processing it (bad signature, inactive client,
/// invalid body, rate limit). Nothing was issued.
/// </summary>
public sealed class RewardEngineRejectedException(int statusCode, string? engineCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string? EngineCode { get; } = engineCode;
}

/// <summary>
/// The request may have reached the engine but no usable answer came back (timeout, network
/// error, 5xx). The reward may or may not have been issued.
/// </summary>
public sealed class RewardEngineNoAnswerException(string message, Exception? inner = null) : Exception(message, inner);
