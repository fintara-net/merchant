using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Common.Outbox;

/// <summary>Queues work to do after the current change is saved.</summary>
public interface IOutbox
{
    /// <summary>
    /// Adds the work to the database. Call it inside the transaction of the change that needs
    /// it: if that rolls back, the work is never done.
    /// </summary>
    Task EnqueueAsync(string kind, Guid subjectId, CancellationToken cancellationToken = default);
}

/// <summary>What <see cref="OutboxProcessor"/> needs from the database.</summary>
public interface IOutboxStore
{
    /// <summary>Pending work that is due and not held by another worker, oldest first</summary>
    Task<IReadOnlyList<OutboxMessage>> DueAsync(DateTime utcNow, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes the message until <paramref name="leaseUntil"/>, unless another worker holds it.
    /// True when this caller got it.
    /// </summary>
    Task<bool> TryClaimAsync(Guid id, DateTime utcNow, DateTime leaseUntil, CancellationToken cancellationToken = default);

    Task SaveAsync(OutboxMessage message, CancellationToken cancellationToken = default);
}
