using System.Text.Json;
using PermissionApp.Application.Common;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence;

public sealed class EfAuditLog : IAuditLog
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly AppDbContext _dbContext;

    public EfAuditLog(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task WriteAsync(Guid actorUserId, string action, string entityType, Guid? entityId, object? details = null, CancellationToken cancellationToken = default)
    {
        var json = details is null ? null : JsonSerializer.Serialize(details, JsonOptions);
        _dbContext.AuditLogs.Add(new AuditLog(actorUserId, action, entityType, entityId, json));
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
