namespace PermissionApp.Application.Features.Tenants;

public sealed record CreateTenantRequestDto(string Name, string Code, string? Description);
