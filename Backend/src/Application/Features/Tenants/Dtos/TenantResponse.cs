namespace PermissionApp.Application.Features.Tenants;

public sealed record TenantResponse(
    Guid Id,
    string Name,
    string Code,
    string? Description,
    string Status,
    DateTime CreatedAt);
