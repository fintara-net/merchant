using MediatR;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Branches;

public sealed record ChangeBranchStatusCommand(Guid Id, BranchStatus NewStatus) : IRequest<bool>;
