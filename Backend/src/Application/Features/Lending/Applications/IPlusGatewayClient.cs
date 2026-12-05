using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Lending.Applications;

/// <summary>The customer's code: shown on screen while the Plus Gateway is simulated.</summary>
public sealed record OtpSent(string DemoCode, DateTime ExpiresAt);

/// <summary>The bank's answer, from its credit scoring model, through the Plus Gateway.</summary>
public sealed record BankDecision(bool Approved, long? EligibleLoanPaisa, string? Message);

/// <summary>A QR for the customer to pay from their mobile banking app.</summary>
public sealed record QrCode(string Ref, string Payload, DateTime ExpiresAt);

/// <summary>
/// The steps of an application that go through the Plus Gateway (and the bank behind it). The
/// gateway can't do them yet, so <c>SimulatedPlusGateway</c> stands in: the code is a dummy, the
/// bank answers by demo rules and the QR is pretend. A live version replaces it later; nothing
/// else changes.
/// </summary>
public interface IPlusGatewayClient
{
    /// <summary>True while a stand-in is answering: the screens show demo tools.</summary>
    bool IsSimulated { get; }

    /// <summary>How long the bank takes to answer once the customer verifies the code.</summary>
    TimeSpan ReviewTime { get; }

    Task<OtpSent> SendOtpAsync(LoanApplication application, DateTime now, CancellationToken cancellationToken);

    Task<bool> VerifyOtpAsync(LoanApplication application, string code, CancellationToken cancellationToken);

    /// <param name="accountNumber">The customer's account, decrypted for the bank.</param>
    Task<BankDecision> DecideAsync(LoanApplication application, string accountNumber, CancellationToken cancellationToken);

    Task<QrCode> CreateQrAsync(LoanApplication application, long amountPaisa, DateTime now, CancellationToken cancellationToken);

    /// <summary>The loan account the bank opens when it books the loan.</summary>
    Task<string> BookAsync(LoanApplication application, CancellationToken cancellationToken);
}
