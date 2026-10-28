namespace PermissionApp.Application.Features.Tenants;

public sealed record UpdateTenantRequest(string Name, string Code, string? Description);
