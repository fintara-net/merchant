using MediatR;

namespace PermissionApp.Application.Features.Auth;

public sealed record RefreshTokenRequest(string RawToken) : IRequest<LoginResult>;
