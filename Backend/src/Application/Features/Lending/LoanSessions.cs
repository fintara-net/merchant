using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace PermissionApp.Application.Features.Lending;

/// <summary>
/// The loan requests this server sent, for 30 minutes. Only a reference we requested, by the same
/// user, can be confirmed, and a confirmed one keeps its QR so a retry with the same code gets it
/// back without asking LOS again (LOS may already count the code as used). In memory, no
/// database: a restart means starting the application again.
/// </summary>
public sealed class LoanSessions(TimeProvider clock)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    private readonly ConcurrentDictionary<string, Session> _sessions = new();

    public void Start(string referenceNumber, Guid callerId, decimal downPayment)
    {
        Prune();
        _sessions.TryAdd(referenceNumber, new Session(callerId, downPayment, clock.GetUtcNow()));
    }

    /// <summary>The session, or null when it is unknown, expired or someone else's</summary>
    public Session? Find(string referenceNumber, Guid callerId)
    {
        Prune();
        return _sessions.TryGetValue(referenceNumber, out var s) && s.CallerId == callerId ? s : null;
    }

    private void Prune()
    {
        var now = clock.GetUtcNow();
        foreach (var (reference, s) in _sessions)
        {
            if (now - s.StartedAt > Lifetime) _sessions.TryRemove(reference, out _);
        }
    }

    public sealed class Session(Guid callerId, decimal downPayment, DateTimeOffset startedAt)
    {
        public Guid CallerId { get; } = callerId;
        public decimal DownPayment { get; } = downPayment;
        public DateTimeOffset StartedAt { get; } = startedAt;

        /// <summary>One confirmation at a time per request</summary>
        public SemaphoreSlim Lock { get; } = new(1, 1);

        public LoanConfirmation? Confirmed { get; private set; }
        private string? _codeHash;

        public void Confirm(LoanConfirmation confirmation, string code)
        {
            Confirmed = confirmation;
            _codeHash = Hash(code);
        }

        public bool ConfirmedWith(string code) => _codeHash == Hash(code);

        // Kept as a hash: the code itself is never stored
        private static string Hash(string code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
    }
}
