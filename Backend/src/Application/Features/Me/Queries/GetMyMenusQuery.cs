using MediatR;

namespace PermissionApp.Application.Features.Me;

public sealed record GetMyMenusQuery(Guid UserId, Guid? TenantId) : IRequest<IReadOnlyList<MenuItemResponse>>;
