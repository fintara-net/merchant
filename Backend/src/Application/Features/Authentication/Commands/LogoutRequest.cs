using MediatR;

namespace PermissionApp.Application.Features.Authentication;

public sealed record LogoutRequest(string RawToken) : IRequest;
