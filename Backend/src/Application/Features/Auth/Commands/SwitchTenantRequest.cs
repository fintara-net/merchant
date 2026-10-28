using MediatR;

namespace PermissionApp.Application.Features.Auth;

public sealed record SwitchTenantRequest(Guid UserId, Guid TenantId, string CurrentRawRefreshToken) : IRequest<LoginResult>;
