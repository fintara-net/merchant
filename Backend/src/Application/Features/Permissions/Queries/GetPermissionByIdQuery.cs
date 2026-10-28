using MediatR;

namespace PermissionApp.Application.Features.Permissions;

public sealed record GetPermissionByIdQuery(Guid Id) : IRequest<PermissionResponse?>;
