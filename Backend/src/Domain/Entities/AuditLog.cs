namespace PermissionApp.Domain.Entities;

/// <summary>One change made through the dashboard: who did what to which record, and when.</summary>
public sealed class AuditLog
{
    public AuditLog(Guid actorUserId, string action, string entityType, Guid? entityId, string? details)
    {
        Id = Guid.NewGuid();
        ActorUserId = actorUserId;
        Action = action;
        EntityType = entityType;
        EntityId = entityId;
        Details = details;
        CreatedAt = DateTime.UtcNow;
    }

    public Guid Id { get; private set; }
    public Guid ActorUserId { get; private set; }
    /// <summary>e.g. "merchant.created", "user.locked"</summary>
    public string Action { get; private set; }
    public string EntityType { get; private set; }
    public Guid? EntityId { get; private set; }
    /// <summary>JSON with the values that changed. Never holds secrets.</summary>
    public string? Details { get; private set; }
    public DateTime CreatedAt { get; private set; }
}
