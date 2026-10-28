using MediatR;

namespace PermissionApp.Application.Features.Users;

public sealed record GetSystemUserRolesQuery(Guid UserId) : IRequest<IReadOnlyList<Guid>>;
