using MediatR;

namespace PermissionApp.Application.Features.Authentication;

public sealed record SwitchTenantRequest(Guid UserId, Guid TenantId, string CurrentRawRefreshToken) : IRequest<LoginResult>;
