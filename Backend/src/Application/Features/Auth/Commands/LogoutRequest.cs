using MediatR;

namespace PermissionApp.Application.Features.Auth;

public sealed record LogoutRequest(string RawToken) : IRequest;
