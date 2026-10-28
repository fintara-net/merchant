using MediatR;

namespace PermissionApp.Application.Features.Permissions;

public sealed record GetPermissionModulesQuery : IRequest<IReadOnlyList<string>>;
