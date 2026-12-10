namespace PermissionApp.Domain.Entities;

public enum OutboxStatus
{
    Pending = 0,
    Done = 1,
    /// <summary>Given up after the last attempt, or nothing handles its kind</summary>
    Failed = 2
}

/// <summary>
/// Work to do after a change is saved, such as sending an email. It is added in the same
/// transaction as the change, so the two are saved together or not at all, and a background
/// worker does the work with retries. It names its subject (for example a user) and never holds
/// the content itself, so nothing secret is stored here.
/// </summary>
public sealed class OutboxMessage
{
    /// <summary>The longest <see cref="LastError"/> kept</summary>
    public const int MaxErrorLength = 200;

    public Guid Id { get; private set; }

    /// <summary>What to do, e.g. "user.credentials"; picks the handler</summary>
    public string Kind { get; private set; } = null!;

    /// <summary>What it is about, e.g. the user's id</summary>
    public Guid SubjectId { get; private set; }

    public OutboxStatus Status { get; private set; }
    public int Attempts { get; private set; }
    public DateTime CreatedAt { get; private set; }

    /// <summary>Not tried again before this</summary>
    public DateTime NextAttemptAt { get; private set; }

    /// <summary>A worker is doing it until then; after that another may take it over</summary>
    public DateTime? LeaseUntil { get; private set; }

    public DateTime? CompletedAt { get; private set; }

    /// <summary>Why the last attempt failed: a short reason, never message content</summary>
    public string? LastError { get; private set; }

    private OutboxMessage() { }

    public OutboxMessage(string kind, Guid subjectId, DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(kind)) throw new ArgumentException("A kind is required.", nameof(kind));

        Id = Guid.NewGuid();
        Kind = kind;
        SubjectId = subjectId;
        Status = OutboxStatus.Pending;
        CreatedAt = utcNow;
        NextAttemptAt = utcNow;
    }

    public void Succeeded(DateTime utcNow)
    {
        Attempts++;
        Status = OutboxStatus.Done;
        CompletedAt = utcNow;
        LeaseUntil = null;
        LastError = null;
    }

    /// <summary>A failed attempt: tried again after <paramref name="retryAfter"/>, or given up when null.</summary>
    public void Failed(DateTime utcNow, string reason, TimeSpan? retryAfter)
    {
        Attempts++;
        LeaseUntil = null;
        LastError = reason.Length > MaxErrorLength ? reason[..MaxErrorLength] : reason;
        if (retryAfter is { } wait)
        {
            NextAttemptAt = utcNow + wait;
        }
        else
        {
            Status = OutboxStatus.Failed;
            CompletedAt = utcNow;
        }
    }
}
