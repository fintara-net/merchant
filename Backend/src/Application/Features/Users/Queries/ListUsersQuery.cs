using MediatR;

namespace PermissionApp.Application.Features.Users;

public sealed record ListUsersQuery(Guid? CallerTenantId) : IRequest<IReadOnlyList<UserResponse>>;
