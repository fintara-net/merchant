namespace PermissionApp.Application.Features.Roles;

public sealed record CreateRoleRequestDto(string Name, string Code, string? Description);
