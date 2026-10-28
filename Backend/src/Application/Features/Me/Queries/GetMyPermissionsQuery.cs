using MediatR;

namespace PermissionApp.Application.Features.Me;

public sealed record GetMyPermissionsQuery(Guid UserId, Guid? TenantId) : IRequest<IReadOnlyDictionary<string, int>>;