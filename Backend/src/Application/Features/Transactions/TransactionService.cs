using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Transactions;

/// <summary>
/// Lists sales for the signed-in user. Bank and merchant users only ever get their own
/// organisation's transactions: the scope comes from their account, never from the request.
///
/// Transactions are matched to dashboard organisations by code: a transaction's merchantId is
/// the merchant's code, and its swiftCode is the bank's SWIFT code.
/// </summary>
public sealed class TransactionService
{
    private const int MaxPageSize = 100;

    /// <summary>Nepal Time has no daylight saving, so a fixed offset is exact.</summary>
    private static readonly TimeSpan NepalOffset = new(5, 45, 0);

    private readonly IUserRepository _users;
    private readonly ITenantRepository _tenants;
    private readonly ITransactionSource _source;
    private readonly TimeProvider _time;

    public TransactionService(IUserRepository users, ITenantRepository tenants, ITransactionSource source, TimeProvider time)
    {
        _users = users;
        _tenants = tenants;
        _source = source;
        _time = time;
    }

    public async Task<TransactionPage> SearchAsync(Guid callerId, TransactionQuery query, CancellationToken cancellationToken)
    {
        var caller = await _users.GetByIdAsync(callerId, cancellationToken)
            ?? throw new ForbiddenAccessException("Unknown user.");

        // Bank and merchant users must always be filtered; never fall through to everything
        if (caller.Type != UserType.SuperAdmin && caller.OrganisationId is null)
        {
            throw new ForbiddenAccessException("This account has no organisation.");
        }

        var q = Normalise(query);
        var empty = new TransactionPage([], q.Page, q.PageSize, 0);

        var merchants = await _tenants.GetByTypeAsync(TenantType.Merchant, cancellationToken);
        var banks = await _tenants.GetByTypeAsync(TenantType.Bank, cancellationToken);

        // The user's own organisation always wins over the bank or merchant they asked for
        var merchantId = caller.Type == UserType.Merchant ? caller.OrganisationId : q.MerchantId;
        var bankId = caller.Type == UserType.Bank ? caller.OrganisationId : q.BankId;

        List<string>? merchantCodes = null;
        if (merchantId is { } mid)
        {
            var merchant = merchants.FirstOrDefault(m => m.Id == mid);
            if (merchant is null)
            {
                return empty;
            }
            merchantCodes = [merchant.Code];
        }

        string? swiftCode = null;
        if (bankId is { } bid)
        {
            var bank = banks.FirstOrDefault(b => b.Id == bid);
            if (bank is null)
            {
                return empty;
            }
            swiftCode = bank.SwiftCode ?? bank.Code;
        }

        // Store search: merchants whose name contains the text, within the user's scope
        if (q.SearchBy == "store" && q.Q is { } storeText)
        {
            var named = merchants
                .Where(m => m.Name.Contains(storeText, StringComparison.OrdinalIgnoreCase))
                .Select(m => m.Code);
            merchantCodes = merchantCodes is null ? named.ToList() : merchantCodes.Intersect(named).ToList();
            if (merchantCodes.Count == 0)
            {
                return empty;
            }
        }

        var (fromUtc, toUtc) = PeriodOf(q.Range!);
        var search = new TransactionSearch(
            fromUtc, toUtc, q.Status, q.Mode, merchantCodes, swiftCode,
            TerminalId: q.SearchBy == "tid" ? q.Q : null,
            Rrn: q.SearchBy == "rrn" ? q.Q : null,
            CardNumber: q.SearchBy == "card" ? q.Q?.Replace(" ", "") : null,
            q.Page, q.PageSize);

        var page = await _source.SearchAsync(search, cancellationToken);

        var merchantNames = merchants.GroupBy(m => m.Code).ToDictionary(g => g.Key, g => g.First().Name);
        var bankNames = banks.GroupBy(b => b.SwiftCode ?? b.Code).ToDictionary(g => g.Key, g => g.First().Name);
        var items = page.Items.Select(r => ToResponse(r, merchantNames, bankNames)).ToList();
        return new TransactionPage(items, q.Page, q.PageSize, page.Total);
    }

    /// <summary>The period as UTC instants, using calendar days in Nepal Time.</summary>
    private (DateTime FromUtc, DateTime? ToUtc) PeriodOf(string range)
    {
        var now = _time.GetUtcNow().ToOffset(NepalOffset);
        var today = new DateTimeOffset(now.Date, NepalOffset);
        return range switch
        {
            "today" => (today.UtcDateTime, null),
            "yesterday" => (today.AddDays(-1).UtcDateTime, today.UtcDateTime),
            "30d" => (today.AddDays(-29).UtcDateTime, null),
            "month" => (new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, NepalOffset).UtcDateTime, null),
            _ => (today.AddDays(-6).UtcDateTime, null), // "7d", including today
        };
    }

    private static TransactionResponse ToResponse(
        TransactionRecord r, Dictionary<string, string> merchantNames, Dictionary<string, string> bankNames) =>
        new(
            Id: r.Id.ToString(),
            StoreName: r.MerchantCode is not null && merchantNames.TryGetValue(r.MerchantCode, out var store)
                ? store
                : r.MerchantCode ?? "Unknown merchant",
            StoreAddress: "", // merchants have no address yet; stores come with onboarding
            TerminalId: r.TerminalId ?? "",
            Rrn: r.Rrn,
            BankName: r.SwiftCode is not null && bankNames.TryGetValue(r.SwiftCode, out var bank) ? bank : r.SwiftCode ?? "",
            CardNumber: r.CardNumber ?? "",
            ApprovalCode: r.AuthCode ?? "",
            CreatedAt: DateTime.SpecifyKind(r.ReceivedAtUtc, DateTimeKind.Utc),
            Amount: (long)decimal.Round(r.TotalAmount * 100, MidpointRounding.AwayFromZero),
            Currency: r.CurrencyCode,
            TenureMonths: 0, // not sent by the transactions API yet
            PaymentMode: r.Channel is "Fonepay" or "Nepalpay" ? "qr" : "card",
            Status: r.Status);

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
