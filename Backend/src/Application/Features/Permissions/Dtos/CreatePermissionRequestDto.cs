namespace PermissionApp.Application.Features.Permissions;

public sealed record CreatePermissionRequestDto(
    string Code,
    string Name,
    string Module,
    string? Description);
