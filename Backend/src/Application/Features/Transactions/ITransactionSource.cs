namespace PermissionApp.Application.Features.Transactions;

/// <summary>
/// Where transactions come from: the external transactions API. Implement this once its
/// address, credentials and response format are known, and register it instead of the
/// empty placeholder in Infrastructure.
///
/// The query passed in is already scoped to the signed-in user: a bank user's query always
/// carries their own BankId, a merchant user's their own MerchantId. The source must apply
/// both filters when present.
/// </summary>
public interface ITransactionSource
{
    Task<TransactionPage> SearchAsync(TransactionQuery query, CancellationToken cancellationToken = default);
}
