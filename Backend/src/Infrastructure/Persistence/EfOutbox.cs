using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Common.Outbox;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence;

/// <summary>The outbox table, on the request's (or the worker's) DbContext.</summary>
public sealed class EfOutbox : IOutbox, IOutboxStore
{
    private readonly AppDbContext _db;
    private readonly TimeProvider _time;

    public EfOutbox(AppDbContext db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    public async Task EnqueueAsync(string kind, Guid subjectId, CancellationToken cancellationToken = default)
    {
        _db.OutboxMessages.Add(new OutboxMessage(kind, subjectId, _time.GetUtcNow().UtcDateTime));
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<OutboxMessage>> DueAsync(DateTime utcNow, int take, CancellationToken cancellationToken = default) =>
        await _db.OutboxMessages
            .Where(m => m.Status == OutboxStatus.Pending && m.NextAttemptAt <= utcNow
                        && (m.LeaseUntil == null || m.LeaseUntil < utcNow))
            .OrderBy(m => m.NextAttemptAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// One conditional update, so two workers can never both get the message: whoever changes the
    /// row first owns it. Works the same on PostgreSQL and SQLite.
    /// </summary>
    public async Task<bool> TryClaimAsync(Guid id, DateTime utcNow, DateTime leaseUntil, CancellationToken cancellationToken = default)
    {
        var claimed = await _db.OutboxMessages
            .Where(m => m.Id == id && m.Status == OutboxStatus.Pending
                        && (m.LeaseUntil == null || m.LeaseUntil < utcNow))
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.LeaseUntil, leaseUntil), cancellationToken) == 1;

        // The update went straight to the database: refresh a copy this context holds, so
        // clearing the lease later is seen as a change and saved
        if (claimed && _db.ChangeTracker.Entries<OutboxMessage>().FirstOrDefault(e => e.Entity.Id == id) is { } entry)
        {
            await entry.ReloadAsync(cancellationToken);
        }
        return claimed;
    }

    public async Task SaveAsync(OutboxMessage message, CancellationToken cancellationToken = default)
    {
        // A handler's failed transaction clears the context, which forgets the message
        if (_db.Entry(message).State == EntityState.Detached)
        {
            _db.OutboxMessages.Update(message);
        }
        await _db.SaveChangesAsync(cancellationToken);
    }
}
