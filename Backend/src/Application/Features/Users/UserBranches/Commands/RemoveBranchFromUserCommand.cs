using MediatR;

namespace PermissionApp.Application.Features.Users;

public sealed record RemoveBranchFromUserCommand(Guid UserId, Guid BranchId, Guid? CallerTenantId) : IRequest<bool>;
