using PermissionApp.Application.Common;

namespace PermissionApp.Application.Features.Lending;

/// <summary>Digital Lending through the lending system (LOS)</summary>
public sealed class LendingService(ILosClient los, LoanRequestGuard guard)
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

        return await guard.RunOnceAsync(callerId, request, () => los.RequestLoanAsync(request, bank.Code));
    }
}
