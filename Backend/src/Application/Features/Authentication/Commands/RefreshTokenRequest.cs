using MediatR;

namespace PermissionApp.Application.Features.Authentication;

public sealed record RefreshTokenRequest(string RawToken) : IRequest<LoginResult>;
