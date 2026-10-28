using MediatR;

namespace PermissionApp.Application.Features.Users;

public sealed record GetUserByIdQuery(Guid Id, Guid? CallerTenantId) : IRequest<UserResponse?>;
