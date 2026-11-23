using PermissionApp.Application.Common;

namespace PermissionApp.Application.Features.Lending;

/// <summary>Digital Lending through the lending system (LOS)</summary>
public sealed class LendingService(ILosClient los, LoanRequestGuard guard, LoanSessions sessions)
{
    public Task<IReadOnlyList<LendingBank>> BanksAsync(CancellationToken cancellationToken) =>
        los.GetBanksAsync(cancellationToken);

    /// <summary>Sends the request to LOS once; LOS texts the customer a code</summary>
    public async Task<LoanRequestResult> RequestLoanAsync(Guid callerId, LoanRequest request, CancellationToken cancellationToken)
    {
        var banks = await los.GetBanksAsync(cancellationToken);
        var bank = banks.FirstOrDefault(b => b.Id == request.BankId);
        if (bank is null || string.IsNullOrWhiteSpace(bank.Code))
        {
            throw new FieldErrorsException("bankId", "This bank isn't available for loans right now. Choose another.");
        }

        var result = await guard.RunOnceAsync(callerId, request, () => los.RequestLoanAsync(request, bank.Code));
        sessions.Start(result.ReferenceNumber, callerId, request.DownPayment);
        return result;
    }

    /// <summary>
    /// Confirms a request this user sent with the customer's code; LOS answers with the down payment
    /// as a QR. Asking again with the same code after a success returns the same QR.
    /// </summary>
    public async Task<LoanConfirmationResult> ConfirmLoanAsync(
        Guid callerId, string referenceNumber, string code, CancellationToken cancellationToken)
    {
        var session = sessions.Find(referenceNumber, callerId)
            ?? throw new NotFoundException("This loan request has expired or wasn't sent from your account. Start a new application.");

        await session.Lock.WaitAsync(cancellationToken);
        try
        {
            if (session.Confirmed is { } done)
            {
                return session.ConfirmedWith(code)
                    ? Result(done)
                    : throw new FieldErrorsException("code", "This request is already confirmed. Use the code that confirmed it.");
            }

            var confirmation = await los.ConfirmLoanAsync(referenceNumber, code);
            session.Confirm(confirmation, code);
            return Result(confirmation);
        }
        finally
        {
            session.Lock.Release();
        }

        LoanConfirmationResult Result(LoanConfirmation c) =>
            new(c.ReferenceNumber, c.Amount, c.QrString, session.DownPayment);
    }
}
