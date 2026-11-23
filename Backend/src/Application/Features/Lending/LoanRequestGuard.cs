using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace PermissionApp.Application.Features.Lending;

/// <summary>
/// Each loan request sends the customer an SMS, so a double click or a retry of the same
/// attempt must not reach LOS twice. The dashboard sends a key per attempt; a request with the
/// same key and the same details within 10 minutes gets the first answer back. Failures are
/// forgotten, so a fixed request can be sent again. Kept in memory: one server.
/// </summary>
public sealed class LoanRequestGuard(TimeProvider clock)
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<string, Entry> _entries = new();

    public async Task<LoanRequestResult> RunOnceAsync(Guid callerId, LoanRequest request, Func<Task<LoanRequestResult>> send)
    {
        var now = clock.GetUtcNow();
        foreach (var (k, old) in _entries)
        {
            if (now - old.At > Window) _entries.TryRemove(k, out _);
        }

        var key = KeyFor(callerId, request);
        var entry = _entries.GetOrAdd(key, _ => new Entry(now, new Lazy<Task<LoanRequestResult>>(send)));
        try
        {
            return await entry.Result.Value;
        }
        catch
        {
            _entries.TryRemove(new KeyValuePair<string, Entry>(key, entry));
            throw;
        }
    }

    // A hash, so the customer's details are not kept in memory as text
    private static string KeyFor(Guid callerId, LoanRequest r)
    {
        var text = string.Join('|', callerId, r.RequestKey, r.BankId, r.AccountNumber, r.AccountName, r.Mobile,
            r.ProductName, r.Tenure, r.Mrp, r.DownPayment, r.LoanAmount);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    private sealed record Entry(DateTimeOffset At, Lazy<Task<LoanRequestResult>> Result);
}
