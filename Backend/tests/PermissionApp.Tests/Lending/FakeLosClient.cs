using PermissionApp.Application.Features.Lending;

namespace PermissionApp.Tests.Lending;

/// <summary>Stands in for LOS in service tests: counts calls and can fail once</summary>
internal sealed class FakeLosClient : ILosClient
{
    public int Requests { get; private set; }
    public int Confirmations { get; private set; }
    public bool FailNextRequest { get; set; }
    public Exception? FailNextConfirmation { get; set; }
    public string? LastBankCode { get; private set; }

    public Task<IReadOnlyList<LendingBank>> GetBanksAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<LendingBank>>([new LendingBank("BANK001", "SIDDNPKA", "Siddhartha Bank")]);

    public Task<LoanRequestResult> RequestLoanAsync(LoanRequest request, string bankCode)
    {
        Requests++;
        LastBankCode = bankCode;
        if (FailNextRequest)
        {
            FailNextRequest = false;
            throw new LosUnavailableException("down");
        }
        return Task.FromResult(new LoanRequestResult($"LR-{Requests}"));
    }

    public Task<LoanConfirmation> ConfirmLoanAsync(string referenceNumber, string code)
    {
        Confirmations++;
        if (FailNextConfirmation is { } e)
        {
            FailNextConfirmation = null;
            throw e;
        }
        return Task.FromResult(new LoanConfirmation(referenceNumber, 14_000m, $"QR-{referenceNumber}"));
    }
}
