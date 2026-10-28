using MediatR;

namespace PermissionApp.Application.Features.Me;

public sealed record GetMeQuery(Guid UserId, Guid? TenantId) : IRequest<MeResponse?>;