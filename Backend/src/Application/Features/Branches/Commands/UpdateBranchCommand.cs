using MediatR;

namespace PermissionApp.Application.Features.Branches;

public sealed record UpdateBranchCommand(Guid Id, string Name, string Code) : IRequest<bool>;
