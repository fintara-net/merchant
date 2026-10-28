using MediatR;

namespace PermissionApp.Application.Features.Branches;

public sealed record DeleteBranchCommand(Guid Id) : IRequest<bool>;
