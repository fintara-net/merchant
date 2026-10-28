using MediatR;

namespace PermissionApp.Application.Features.Permissions;

public sealed record ListPermissionsQuery : IRequest<IReadOnlyList<PermissionResponse>>;
