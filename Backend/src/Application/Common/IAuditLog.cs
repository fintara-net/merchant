namespace PermissionApp.Application.Common;

/// <summary>Records who changed what. Never pass passwords or tokens in <c>details</c>.</summary>
public interface IAuditLog
{
    Task WriteAsync(Guid actorUserId, string action, string entityType, Guid? entityId, object? details = null, CancellationToken cancellationToken = default);
}
