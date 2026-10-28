using MediatR;

namespace PermissionApp.Application.Features.Branches;

public sealed record CreateBranchCommand(Guid TenantId, string Name, string Code) : IRequest<Guid>;
