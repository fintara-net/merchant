using MediatR;

namespace PermissionApp.Application.Features.Permissions;

public sealed record CreatePermissionCommand(
    string Code,
    string Name,
    string Module,
    string? Description,
    bool IsSystemPermission) : IRequest<Guid>;
