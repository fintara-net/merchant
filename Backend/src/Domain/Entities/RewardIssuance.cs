using PermissionApp.Domain.Common;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Domain.Entities;

/// <summary>
/// One reward a bank user asked the engine to issue, and what came of it. The customer's mobile
/// number is never stored, only its last digits.
/// </summary>
public sealed class RewardIssuance : BaseEntity
{
    public const int MaxCustomerReferenceLength = 64;
    public const int MaxTextLength = 300;

    // For EF Core
    private RewardIssuance() { }

    public RewardIssuance(
        Guid tenantId,
        Guid userId,
        Guid idempotencyKey,
        RewardProduct product,
        string engineClientId,
        string? customerReference,
        string? recipientNumber,
        string? correlationId)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        if (userId == Guid.Empty) throw new ArgumentException("UserId cannot be empty.", nameof(userId));
        if (idempotencyKey == Guid.Empty) throw new ArgumentException("Idempotency key cannot be empty.", nameof(idempotencyKey));
        if (product.TenantId != tenantId) throw new ArgumentException("The product belongs to another bank.", nameof(product));

        TenantId = tenantId;
        UserId = userId;
        IdempotencyKey = idempotencyKey;
        ProductCode = product.Code;
        ProductName = product.Name;
        EngineClientId = engineClientId;
        CustomerReference = string.IsNullOrWhiteSpace(customerReference) ? null : customerReference.Trim();
        RecipientMasked = Mask(recipientNumber);
        CorrelationId = correlationId;
        Status = RewardIssuanceStatus.Pending;
    }

    public Guid TenantId { get; private set; }

    /// <summary>The dashboard user who issued it.</summary>
    public Guid UserId { get; private set; }

    /// <summary>One per attempt from the dashboard; a repeat with the same key gets this record back.</summary>
    public Guid IdempotencyKey { get; private set; }

    public string ProductCode { get; private set; } = null!;
    public string ProductName { get; private set; } = null!;

    /// <summary>The engine client this was signed as (which bank integration).</summary>
    public string EngineClientId { get; private set; } = null!;

    /// <summary>The bank's own reference for the customer, if they gave one.</summary>
    public string? CustomerReference { get; private set; }

    /// <summary>e.g. "******4567". Never the full number.</summary>
    public string? RecipientMasked { get; private set; }

    public RewardIssuanceStatus Status { get; private set; }

    /// <summary>The engine's request_id.</summary>
    public string? EngineRequestId { get; private set; }

    /// <summary>The engine's transaction id.</summary>
    public string? EngineTransactionId { get; private set; }

    /// <summary>The voucher code handed to the customer, for voucher rewards.</summary>
    public string? VoucherCode { get; private set; }

    public DateTime? VoucherExpiresAt { get; private set; }

    /// <summary>Value the engine recorded, in rupees.</summary>
    public decimal? Amount { get; private set; }

    public string? FailureReason { get; private set; }

    /// <summary>Issued, but the engine flagged something to reconcile (e.g. ledger entry missing).</summary>
    public string? Warning { get; private set; }

    /// <summary>The request id this was issued under, to find it in the logs.</summary>
    public string? CorrelationId { get; private set; }

    public DateTime? CompletedAt { get; private set; }

    public void MarkSucceeded(
        string? engineRequestId, string? engineTransactionId, string? voucherCode, DateTime? voucherExpiresAt,
        decimal? amount, string? warning, DateTime utcNow)
    {
        EnsurePending();
        Status = RewardIssuanceStatus.Succeeded;
        EngineRequestId = engineRequestId;
        EngineTransactionId = engineTransactionId;
        VoucherCode = voucherCode;
        VoucherExpiresAt = voucherExpiresAt;
        Amount = amount;
        Warning = Clip(warning);
        CompletedAt = utcNow;
    }

    public void MarkFailed(string reason, string? engineRequestId, DateTime utcNow)
    {
        EnsurePending();
        Status = RewardIssuanceStatus.Failed;
        FailureReason = Clip(reason);
        EngineRequestId = engineRequestId;
        CompletedAt = utcNow;
    }

    /// <summary>No answer from the engine: the reward may have been issued. Needs reconciling.</summary>
    public void MarkUnknown(string reason, DateTime utcNow)
    {
        EnsurePending();
        Status = RewardIssuanceStatus.Unknown;
        FailureReason = Clip(reason);
        CompletedAt = utcNow;
    }

    private void EnsurePending()
    {
        if (Status != RewardIssuanceStatus.Pending)
        {
            throw new InvalidOperationException("This issuance already has a result.");
        }
    }

    private static string? Clip(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Length <= MaxTextLength ? text : text[..MaxTextLength];

    /// <summary>Keeps the last 4 digits: "9801234567" → "******4567".</summary>
    public static string? Mask(string? number)
    {
        if (string.IsNullOrWhiteSpace(number))
        {
            return null;
        }

        var digits = number.Trim();
        return digits.Length <= 4 ? new string('*', digits.Length) : new string('*', digits.Length - 4) + digits[^4..];
    }
}
