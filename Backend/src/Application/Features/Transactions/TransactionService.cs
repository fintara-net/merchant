using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Transactions;

/// <summary>
/// Lists transactions for the signed-in user. Bank and merchant users only ever get their
/// own organisation's transactions: the scope comes from their account, never from the request.
/// </summary>
public sealed class TransactionService
{
    private const int MaxPageSize = 100;

    private readonly IUserRepository _users;
    private readonly ITransactionSource _source;

    public TransactionService(IUserRepository users, ITransactionSource source)
    {
        _users = users;
        _source = source;
    }

    public async Task<TransactionPage> SearchAsync(Guid callerId, TransactionQuery query, CancellationToken cancellationToken)
    {
        var caller = await _users.GetByIdAsync(callerId, cancellationToken)
            ?? throw new ForbiddenAccessException("Unknown user.");

        var scoped = caller.Type switch
        {
            UserType.SuperAdmin => query,
            UserType.Bank => query with { BankId = caller.OrganisationId },
            UserType.Merchant => query with { MerchantId = caller.OrganisationId },
            _ => throw new ForbiddenAccessException("Unknown user type.")
        };

        // Bank and merchant users must always be filtered; never fall through to everything
        if (caller.Type != UserType.SuperAdmin && caller.OrganisationId is null)
        {
            throw new ForbiddenAccessException("This account has no organisation.");
        }

        scoped = Normalise(scoped);
        return await _source.SearchAsync(scoped, cancellationToken);
    }

    /// <summary>Drops unknown filter values (like the dashboard does) and clamps paging.</summary>
    private static TransactionQuery Normalise(TransactionQuery q) => q with
    {
        Range = Known(q.Range, TransactionFilterValues.Ranges) ?? "7d",
        Status = Known(q.Status, TransactionFilterValues.Statuses),
        Mode = Known(q.Mode, TransactionFilterValues.Modes),
        SearchBy = Known(q.SearchBy, TransactionFilterValues.SearchFields),
        Q = string.IsNullOrWhiteSpace(q.Q) ? null : q.Q.Trim()[..Math.Min(q.Q.Trim().Length, 100)],
        Page = Math.Max(1, q.Page),
        PageSize = Math.Clamp(q.PageSize, 1, MaxPageSize)
    };

    private static string? Known(string? value, string[] allowed) =>
        value is not null && allowed.Contains(value) ? value : null;
}
