using MediatR;

namespace PermissionApp.Application.Features.Auth;

public sealed record LoginRequest(string Username, string Password, Guid? TenantId = null) : IRequest<LoginResult>;