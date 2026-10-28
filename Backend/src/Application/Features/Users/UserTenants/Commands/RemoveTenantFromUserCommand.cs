using MediatR;

namespace PermissionApp.Application.Features.Users;

public sealed record RemoveTenantFromUserCommand(Guid UserId, Guid TenantId) : IRequest<bool>;
