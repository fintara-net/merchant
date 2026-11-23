namespace PermissionApp.Application.Features.Lending;

/// <summary>A bank the lending system (LOS) offers loans through</summary>
public sealed record LendingBank(string Id, string Code, string Name);

/// <summary>
/// A loan request from a store. Amounts are in rupees. Field names match the dashboard's form,
/// so a field error shows under the right input.
/// </summary>
public sealed record LoanRequest(
    Guid RequestKey,
    string BankId,
    string AccountNumber,
    string AccountName,
    string Mobile,
    string ProductName,
    int Tenure,
    decimal Mrp,
    decimal DownPayment,
    decimal LoanAmount);

/// <summary>LOS accepted the request and sent the customer a code</summary>
public sealed record LoanRequestResult(string ReferenceNumber);

/// <summary>LOS confirmed the customer's code: the down payment to collect, as a QR to scan</summary>
public sealed record LoanConfirmation(string ReferenceNumber, decimal Amount, string QrString);

/// <summary>What the dashboard gets back: LOS's confirmation and the down payment we planned</summary>
public sealed record LoanConfirmationResult(string ReferenceNumber, decimal Amount, string QrString, decimal PlannedDownPayment);

/// <summary>The code the customer read out</summary>
public sealed record LoanConfirmationRequest(string Code);

/// <summary>Calls to the lending system (OneBNPL LOS)</summary>
public interface ILosClient
{
    /// <summary>The active banks, by name</summary>
    Task<IReadOnlyList<LendingBank>> GetBanksAsync(CancellationToken cancellationToken);

    /// <summary>
    /// POST loan/request: LOS sends the customer a code by SMS. LOS identifies the bank by its
    /// code (e.g. SIDDNPKA), not its id. Not cancellable once sent, because a half-sent request
    /// may still reach the customer.
    /// </summary>
    Task<LoanRequestResult> RequestLoanAsync(LoanRequest request, string bankCode);

    /// <summary>
    /// POST loan/confirmation with the code the customer received. Not cancellable once sent:
    /// the code may be used up even if the answer is lost.
    /// </summary>
    Task<LoanConfirmation> ConfirmLoanAsync(string referenceNumber, string code);
}

/// <summary>LOS is not set up, didn't answer, or answered with an error</summary>
public sealed class LosUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>LOS refused the request (400) or asked us to slow down (429)</summary>
public sealed class LosRejectedException(int statusCode, string message, int? retryAfterSeconds = null) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public int? RetryAfterSeconds { get; } = retryAfterSeconds;
}
