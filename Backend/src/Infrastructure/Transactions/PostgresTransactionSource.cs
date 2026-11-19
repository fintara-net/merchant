using Npgsql;
using NpgsqlTypes;
using PermissionApp.Application.Features.Transactions;

namespace PermissionApp.Infrastructure.Transactions;

/// <summary>
/// The read-only connection to the txn schema (ConnectionStrings:TransactionsReadOnly, login
/// txn_reader). Kept apart from the dashboard's own EF Core connection on purpose: EF never
/// touches the transaction tables.
/// </summary>
public sealed class TransactionsDatabase(NpgsqlDataSource dataSource) : IAsyncDisposable, IDisposable
{
    public NpgsqlDataSource DataSource { get; } = dataSource;

    public ValueTask DisposeAsync() => DataSource.DisposeAsync();

    public void Dispose() => DataSource.Dispose();
}

/// <summary>
/// Reads sales from txn.transactions with raw SQL. Voids, reversals and refunds are separate rows
/// that point back to their sale, so each sale's final status is worked out here.
/// </summary>
public sealed class PostgresTransactionSource(TransactionsDatabase database) : ITransactionSource
{
    // An approved follow-up on the same terminal that names the sale's batch and its RRN
    // (or, for a reversal without an RRN, its trace number)
    private const string FollowUpMatches = """
        f.status = 'Approved'
        AND f.terminal_id IS NOT DISTINCT FROM s.terminal_id
        AND f.original_batch_number = s.batch_number
        AND (f.original_rrn = s.rrn OR (f.original_rrn IS NULL AND f.original_trace_no = s.trace_no))
        """;

    // $$ so the regex quantifier {4} below stays literal; {{...}} inserts the constant
    private const string Sales = $$"""
        WITH sales AS (
            SELECT s.id, s.merchant_id, s.outlet_id, s.terminal_id, s.rrn, s.swift_code, s.card_no, s.auth_code,
                   s.received_at_utc, s.total_amount, s.currency_code, s.channel,
                   CASE
                       WHEN s.status IN ('Declined', 'Failed') THEN 'failed'
                       WHEN s.status = 'Reversed' OR EXISTS (
                           SELECT 1 FROM txn.transactions f WHERE f.transaction_type = 'Reversal' AND {{FollowUpMatches}}) THEN 'reversed'
                       WHEN EXISTS (
                           SELECT 1 FROM txn.transactions f WHERE f.transaction_type = 'Void' AND {{FollowUpMatches}}) THEN 'voided'
                       WHEN s.status = 'Pending' THEN 'pending'
                       WHEN EXISTS (
                           SELECT 1 FROM txn.transactions f WHERE f.transaction_type = 'Refund' AND {{FollowUpMatches}}) THEN 'refunded'
                       ELSE 'success'
                   END AS final_status
            FROM txn.transactions s
            WHERE s.transaction_type = 'Purchase'
              AND s.received_at_utc >= $1
              AND ($2::timestamptz IS NULL OR s.received_at_utc < $2)
              AND ($3::text IS NULL OR s.channel = ANY (
                       CASE $3 WHEN 'qr' THEN ARRAY['Fonepay', 'Nepalpay'] ELSE ARRAY['Card', 'Switch'] END))
              AND ($4::text[] IS NULL OR s.merchant_id = ANY ($4))
              AND ($5::text IS NULL OR s.swift_code = $5)
              AND ($6::text IS NULL OR s.terminal_id = $6)
              AND ($7::text IS NULL OR s.rrn = $7)
              AND ($8::text IS NULL OR CASE WHEN $8 ~ '^[0-9]{4}$' THEN right(s.card_no, 4) = $8 ELSE s.card_no = $8 END)
        )
        """;

    private const string CountSql = $"{Sales} SELECT count(*) FROM sales WHERE ($9::text IS NULL OR final_status = $9)";

    private const string PageSql = $"""
        {Sales}
        SELECT id, merchant_id, outlet_id, terminal_id, rrn, swift_code, card_no, auth_code,
               received_at_utc, total_amount, currency_code, channel, final_status
        FROM sales
        WHERE ($9::text IS NULL OR final_status = $9)
        ORDER BY received_at_utc DESC, id DESC
        LIMIT $10 OFFSET $11
        """;

    private const string ActivitySql = """
        SELECT EXISTS (SELECT 1 FROM txn.transactions WHERE merchant_id = $1)
            OR EXISTS (SELECT 1 FROM txn.settlements WHERE merchant_id = $1)
        """;

    public async Task<TransactionRecordPage> SearchAsync(TransactionSearch search, CancellationToken cancellationToken = default)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync(cancellationToken);

        await using var count = new NpgsqlCommand(CountSql, connection);
        AddFilters(count.Parameters, search);
        var total = Convert.ToInt32(await count.ExecuteScalarAsync(cancellationToken));
        if (total == 0)
        {
            return new TransactionRecordPage([], 0);
        }

        await using var page = new NpgsqlCommand(PageSql, connection);
        AddFilters(page.Parameters, search);
        page.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = search.PageSize });
        page.Parameters.Add(new NpgsqlParameter
        {
            NpgsqlDbType = NpgsqlDbType.Integer,
            Value = (search.Page - 1) * search.PageSize
        });

        var items = new List<TransactionRecord>();
        await using var reader = await page.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new TransactionRecord(
                Id: reader.GetGuid(0),
                MerchantCode: NullableString(reader, 1),
                OutletId: NullableString(reader, 2),
                TerminalId: NullableString(reader, 3),
                Rrn: reader.GetString(4),
                SwiftCode: NullableString(reader, 5),
                CardNumber: NullableString(reader, 6),
                AuthCode: NullableString(reader, 7),
                ReceivedAtUtc: reader.GetDateTime(8),
                TotalAmount: reader.GetDecimal(9),
                CurrencyCode: reader.GetString(10),
                Channel: reader.GetString(11),
                Status: reader.GetString(12)));
        }
        return new TransactionRecordPage(items, total);
    }

    public async Task<bool> HasMerchantActivityAsync(string merchantCode, CancellationToken cancellationToken = default)
    {
        await using var command = database.DataSource.CreateCommand(ActivitySql);
        command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = merchantCode });
        return await command.ExecuteScalarAsync(cancellationToken) is true;
    }

    /// <summary>Parameters $1 to $9, in the order the SQL above uses them.</summary>
    private static void AddFilters(NpgsqlParameterCollection p, TransactionSearch s)
    {
        Add(p, NpgsqlDbType.TimestampTz, DateTime.SpecifyKind(s.FromUtc, DateTimeKind.Utc));
        Add(p, NpgsqlDbType.TimestampTz, s.ToUtc is { } to ? DateTime.SpecifyKind(to, DateTimeKind.Utc) : null);
        Add(p, NpgsqlDbType.Text, s.Mode);
        Add(p, NpgsqlDbType.Array | NpgsqlDbType.Text, s.MerchantCodes?.ToArray());
        Add(p, NpgsqlDbType.Text, s.SwiftCode);
        Add(p, NpgsqlDbType.Text, s.TerminalId);
        Add(p, NpgsqlDbType.Text, s.Rrn);
        Add(p, NpgsqlDbType.Text, s.CardNumber);
        Add(p, NpgsqlDbType.Text, s.Status);
    }

    private static void Add(NpgsqlParameterCollection parameters, NpgsqlDbType type, object? value) =>
        parameters.Add(new NpgsqlParameter { NpgsqlDbType = type, Value = value ?? DBNull.Value });

    private static string? NullableString(NpgsqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
}
