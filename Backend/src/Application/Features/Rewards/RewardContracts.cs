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
/// A bank's engine client, on/off and reward list, and optionally a new engine secret.
/// <paramref name="Secret"/> is write-only: null or empty keeps the secret already saved; a value
/// replaces it. It is required the first time a bank is set up. It is never sent back.
/// </summary>
public sealed record SaveRewardIntegrationRequest(
    string EngineClientId,
    string? Secret,
    bool IsActive,
    IReadOnlyList<RewardProductInput> Products)
{
    /// <summary>True when this save sets or replaces the secret.</summary>
    public bool ReplacesSecret => !string.IsNullOrEmpty(Secret);

    // Records print every property: keep the secret out of logs and exception messages
    public override string ToString() =>
        $"SaveRewardIntegrationRequest {{ EngineClientId = {EngineClientId}, ReplacesSecret = {ReplacesSecret}, IsActive = {IsActive}, Products = {Products?.Count ?? 0} }}";
}

/// <summary>
/// A bank's integration as the super admin sees it. The secret is never included: only whether
/// one is saved and usable (<paramref name="SecretAvailable"/>), where it is kept, and when it
/// was last replaced.
/// </summary>
public sealed record RewardIntegrationResponse(
    Guid BankId,
    string BankName,
    bool Configured,
    string? EngineClientId,
    // An opaque name for the secret, never the secret itself
    string? SecretReference,
    // Whether the secret can be read on this server right now
    bool SecretAvailable,
    // "stored" (encrypted secret store), "configuration" (legacy server setting) or null
    string? SecretSource,
    DateTime? SecretUpdatedAt,
    // Whether this server can save secrets from the dashboard (its encryption key is set)
    bool SecretStorageReady,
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

/// <summary>
/// What a product code is in the engine, as the calling client sees it
/// (GET /api/v1/redeem/resolve/:code). A client bound to one bank sees other banks' codes as
/// <see cref="Kinds.None"/>.
/// </summary>
public sealed record EngineProductInfo(string Kind, bool IsActive, bool RequiresPayout, int? AvailableCount)
{
    public static class Kinds
    {
        /// <summary>A single product: a payout (Khalti top-up) when RequiresPayout, otherwise a single voucher.</summary>
        public const string Product = "product";

        /// <summary>A voucher pool head: hands out one pooled voucher per redemption.</summary>
        public const string Pool = "pool";

        /// <summary>No product with this code for this client.</summary>
        public const string None = "none";
    }

    /// <summary>The engine needs recipient_number to redeem it (a payout).</summary>
    public bool NeedsMobileNumber => Kind == Kinds.Product && RequiresPayout;
}

/// <summary>Calls the redemption engine's partner (HMAC) API.</summary>
public interface IRewardEngineClient
{
    /// <summary>
    /// GET /api/v1/redeem/resolve/:code, signed with <paramref name="credentials"/>. Read-only:
    /// nothing is redeemed. Throws <see cref="RewardEngineRejectedException"/> when the engine
    /// refuses the request (e.g. 401 for a wrong client id or secret),
    /// <see cref="RewardEngineNoAnswerException"/> when it can't be reached, and
    /// <see cref="RewardsUnavailableException"/> when no engine is configured.
    /// </summary>
    Task<EngineProductInfo> ResolveAsync(EngineCredentials credentials, string productCode, CancellationToken cancellationToken);

    /// <summary>
    /// POST /api/v1/redeem, signed with <paramref name="credentials"/>. Not cancellable once
    /// sent. Throws <see cref="RewardEngineRejectedException"/> when the engine refuses the
    /// request without processing it, and <see cref="RewardEngineNoAnswerException"/> when the
    /// outcome is unknown.
    /// </summary>
    Task<EngineRedeemResult> RedeemAsync(EngineCredentials credentials, EngineRedeemRequest request);
}

/// <summary>Where a bank's engine secret is kept.</summary>
public enum RewardSecretSource
{
    /// <summary>Saved from the dashboard into the server-side secret store.</summary>
    Stored,

    /// <summary>Legacy: a named setting in server configuration (RewardEngine:Secrets:&lt;reference&gt;).</summary>
    Configuration
}

/// <summary>
/// Keeps banks' engine HMAC secrets on the server. The database row of an integration holds only
/// the reference this store hands back. Every call is scoped to one bank: a reference saved for
/// one bank never resolves, and can't be deleted, for another.
/// </summary>
public interface IRewardSecretStore
{
    /// <summary>Whether <see cref="SaveAsync"/> works on this server (e.g. its encryption key is configured).</summary>
    bool CanSave { get; }

    /// <summary>
    /// Saves <paramref name="secret"/> for <paramref name="tenantId"/> under a new reference and
    /// returns that reference. Never overwrites an existing secret, so a failed save or a failed
    /// switch-over leaves the bank's current secret untouched. Throws
    /// <see cref="RewardSecretStorageUnavailableException"/> when secrets can't be saved here.
    /// </summary>
    Task<string> SaveAsync(Guid tenantId, string secret, CancellationToken cancellationToken);

    /// <summary>
    /// The secret <paramref name="reference"/> names for <paramref name="tenantId"/>, or null when
    /// there is none, it belongs to another bank, or it can't be read. Never another bank's secret.
    /// </summary>
    Task<string?> GetAsync(Guid tenantId, string reference, CancellationToken cancellationToken);

    /// <summary>Removes a secret this bank no longer uses. Does nothing for another bank's or a configuration reference.</summary>
    Task DeleteAsync(Guid tenantId, string reference, CancellationToken cancellationToken);

    /// <summary>Where a reference points.</summary>
    RewardSecretSource SourceOf(string reference);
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

/// <summary>
/// The server can't save engine secrets (no encryption key configured, or the store failed).
/// Nothing was changed. The message never contains the secret.
/// </summary>
public sealed class RewardSecretStorageUnavailableException(string message) : Exception(message);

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
