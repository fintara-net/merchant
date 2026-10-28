using MediatR;

namespace PermissionApp.Application.Features.Users;

public sealed record AssignBranchToUserCommand(Guid UserId, Guid TenantId, Guid BranchId) : IRequest;
