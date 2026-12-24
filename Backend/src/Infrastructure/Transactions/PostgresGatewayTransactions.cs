using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;
using PermissionApp.Application.Features.Transactions;

namespace PermissionApp.Infrastructure.Transactions;

/// <summary>
/// The read-only connection to the payment gateway's own database (ConnectionStrings:GatewayReadOnly).
/// It's another team's live system, so by default we keep few connections and give up quickly; the
/// connection string can say otherwise.
/// </summary>
public sealed class GatewayDatabase : IAsyncDisposable, IDisposable
{
    private const string Defaults = "Application Name=merchant-dashboard;Timeout=3;Command Timeout=10;Maximum Pool Size=10;";

    private readonly NpgsqlDataSource? _dataSource;

    public GatewayDatabase(string connectionString)
    {
        try
        {
            // Later settings win, so anything in the connection string replaces a default
            var settings = new NpgsqlConnectionStringBuilder(Defaults + connectionString)
            {
                // Dates are stored in UTC; this keeps comparisons right even in a column without a time zone
                Timezone = "UTC"
            };
            _dataSource = NpgsqlDataSource.Create(settings);
        }
        catch (Exception e) when (e is ArgumentException or FormatException or InvalidOperationException or NotSupportedException)
        {
            // Not the exception's message: it can quote the connection string
            Problem = "ConnectionStrings:GatewayReadOnly isn't a valid PostgreSQL connection string.";
        }
    }

    /// <summary>Why the connection can't be used, or null. Never holds any part of the connection string.</summary>
    public string? Problem { get; }

    public NpgsqlDataSource DataSource => _dataSource ?? throw new InvalidOperationException(Problem);

    public ValueTask DisposeAsync() => _dataSource?.DisposeAsync() ?? ValueTask.CompletedTask;

    public void Dispose() => _dataSource?.Dispose();
}

/// <summary>
/// Reads online payments from the gateway's transactions table with raw SQL. The table also holds
/// customers' names, emails and phone numbers, and the merchants table holds secrets: neither is ever
/// selected, and the login should have no right to them (Backend/FINTARA-GATEWAY.md).
/// </summary>
public sealed class PostgresGatewayTransactions(
    GatewayDatabase database, GatewayMerchantIds merchants, ILogger<PostgresGatewayTransactions> logger) : IGatewayTransactions
{
    // The card path stores whatever its provider answers, so anything unknown stays pending: only a
    // definite SUCCESS may read as money received
    private const string Status = "CASE t.status WHEN 'SUCCESS' THEN 'success' WHEN 'FAILED' THEN 'failed' ELSE 'pending' END";

    private const string Filters = $"""
        FROM public.transactions t
        LEFT JOIN public.banks b ON b.id = t."bankId"
        WHERE t."createdAt" >= $1
          AND ($2::timestamptz IS NULL OR t."createdAt" < $2)
          AND ($3::text IS NULL OR {Status} = $3)
          AND ($4::text[] IS NULL OR t."merchantId" = ANY ($4))
          AND ($5::text IS NULL OR b."bankCode" = $5)
          AND ($6::text IS NULL OR t."terminalId" = $6)
          AND ($7::text IS NULL OR t.crrn = $7 OR t."orderId" = $7 OR t."gatewayTransactionId" = $7)
          AND ($8::text[] IS NULL OR t."terminalId" = ANY ($8))
        """;

    private const string CountSql = $"SELECT count(*) {Filters}";

    private const string RowsSql = $"""
        SELECT t.id, t."merchantId", t."terminalId", t.crrn, t."orderId", t."gatewayTransactionId",
               b."bankCode", b.name, t."tenureMonths", t.amount, t.currency, t."createdAt", t.status, {Status}
        {Filters}
        ORDER BY t."createdAt" DESC, t.id DESC
        LIMIT $9 OFFSET $10
        """;

    private const string MerchantSql = """SELECT EXISTS (SELECT 1 FROM public.transactions WHERE "merchantId" = $1)""";

    private const int MaxStatusesLogged = 50;
    private readonly ConcurrentDictionary<string, byte> _unknownStatuses = new();

    public bool CanMatch(TransactionSearch search) =>
        search.Mode is null or TransactionFilterValues.Online
        && search.Status is null or "success" or "failed" or "pending"
        && search.CardNumber is null;

    public async Task<int> CountAsync(TransactionSearch search, CancellationToken cancellationToken = default)
    {
        if (!CanMatch(search))
        {
            return 0;
        }
        await using var command = database.DataSource.CreateCommand(CountSql);
        AddFilters(command.Parameters, search);
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
    }

    public async Task<IReadOnlyList<TransactionRecord>> ReadAsync(
        TransactionSearch search, int skip, int take, CancellationToken cancellationToken = default)
    {
        if (!CanMatch(search))
        {
            return [];
        }
        await using var command = database.DataSource.CreateCommand(RowsSql);
        AddFilters(command.Parameters, search);
        Add(command.Parameters, NpgsqlDbType.Integer, take);
        Add(command.Parameters, NpgsqlDbType.Integer, skip);

        var items = new List<TransactionRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var id = reader.GetInt32(0);
            var orderId = reader.GetString(4);
            WarnIfUnknown(NullableString(reader, 12), id);
            items.Add(new TransactionRecord(
                Id: $"gateway-{id}", // never a Guid, so it can't be another store's id
                MerchantCode: merchants.CodeOf(reader.GetString(1)),
                OutletId: null,
                TerminalId: NullableString(reader, 2),
                Rrn: NullableString(reader, 3) ?? orderId,
                SwiftCode: NullableString(reader, 6),
                CardNumber: null,
                AuthCode: null,
                ReceivedAtUtc: reader.GetDateTime(11),
                TotalAmount: reader.GetDecimal(9),
                CurrencyCode: Currency(NullableString(reader, 10)),
                Channel: TransactionRecord.OnlineChannel,
                Status: reader.GetString(13),
                BankName: NullableString(reader, 7),
                TenureMonths: reader.IsDBNull(8) ? 0 : reader.GetInt32(8),
                OrderId: orderId,
                GatewayTransactionId: NullableString(reader, 5)));
        }
        return items;
    }

    public async Task<bool> HasMerchantAsync(string merchantCode, CancellationToken cancellationToken = default)
    {
        if (merchants.GatewayIdOf(merchantCode) is not { } gatewayId)
        {
            return false;
        }
        await using var command = database.DataSource.CreateCommand(MerchantSql);
        Add(command.Parameters, NpgsqlDbType.Text, gatewayId);
        return await command.ExecuteScalarAsync(cancellationToken) is true;
    }

    /// <summary>Parameters $1 to $8, in the order the SQL above uses them.</summary>
    private void AddFilters(NpgsqlParameterCollection p, TransactionSearch s)
    {
        Add(p, NpgsqlDbType.TimestampTz, DateTime.SpecifyKind(s.FromUtc, DateTimeKind.Utc));
        Add(p, NpgsqlDbType.TimestampTz, s.ToUtc is { } to ? DateTime.SpecifyKind(to, DateTimeKind.Utc) : null);
        Add(p, NpgsqlDbType.Text, s.Status);
        // Merchants without a gateway ID leave the list, never the filter: an empty list matches nothing
        Add(p, NpgsqlDbType.Array | NpgsqlDbType.Text, s.MerchantCodes?.Select(merchants.GatewayIdOf).OfType<string>().ToArray());
        Add(p, NpgsqlDbType.Text, s.SwiftCode);
        Add(p, NpgsqlDbType.Text, s.TerminalId);
        Add(p, NpgsqlDbType.Text, s.Rrn);
        Add(p, NpgsqlDbType.Array | NpgsqlDbType.Text, s.TerminalIds?.ToArray());
    }

    private static void Add(NpgsqlParameterCollection parameters, NpgsqlDbType type, object? value) =>
        parameters.Add(new NpgsqlParameter { NpgsqlDbType = type, Value = value ?? DBNull.Value });

    /// <summary>Text the row didn't carry, whether stored as NULL or blank, is null.</summary>
    private static string? NullableString(NpgsqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) || string.IsNullOrWhiteSpace(reader.GetString(ordinal)) ? null : reader.GetString(ordinal);

    /// <summary>The dashboard needs a three-letter code; amounts are in rupees, so anything else is NPR.</summary>
    private static string Currency(string? stored) =>
        stored?.Trim().ToUpperInvariant() is { Length: 3 } code && code.All(char.IsAsciiLetter) ? code : "NPR";

    /// <summary>Logs each new status once, not every time a list with it is read.</summary>
    private void WarnIfUnknown(string? status, int id)
    {
        if (status is "PENDING" or "SUCCESS" or "FAILED" || _unknownStatuses.Count >= MaxStatusesLogged)
        {
            return;
        }
        // It comes from outside: keep it short and on one line
        var shown = new string((status ?? "(empty)").Where(c => !char.IsControl(c)).Take(40).ToArray());
        if (_unknownStatuses.TryAdd(shown, 0))
        {
            logger.LogWarning("Gateway transaction {Id} has the unknown status {Status}; it is shown as pending", id, shown);
        }
    }
}
