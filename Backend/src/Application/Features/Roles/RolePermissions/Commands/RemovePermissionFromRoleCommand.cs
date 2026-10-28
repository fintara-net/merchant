using MediatR;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Roles;

public sealed record RemovePermissionFromRoleCommand(Guid RoleId, Guid PermissionId, PermissionAction Actions) : IRequest<bool>;
