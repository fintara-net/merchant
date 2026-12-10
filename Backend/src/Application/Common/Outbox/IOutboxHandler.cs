namespace PermissionApp.Application.Common.Outbox;

/// <summary>Does one kind of outbox work, such as sending a new user their credentials.</summary>
public interface IOutboxHandler
{
    /// <summary>The kind of work this handles, e.g. "user.credentials"</summary>
    string Kind { get; }

    /// <summary>
    /// Does the work. Throw to have it tried again later; throw <see cref="OutboxRetryException"/>
    /// to say why in words that are safe to store.
    /// </summary>
    Task HandleAsync(Guid subjectId, CancellationToken cancellationToken);

    /// <summary>Called once, after the last attempt failed</summary>
    Task OnGaveUpAsync(Guid subjectId, CancellationToken cancellationToken);
}

/// <summary>
/// An attempt failed and may work later. <see cref="Exception.Message"/> is stored as the reason,
/// so it must never hold secrets or message content (e.g. "SMTP 421").
/// </summary>
public sealed class OutboxRetryException(string reason, Exception? inner = null) : Exception(reason, inner);
