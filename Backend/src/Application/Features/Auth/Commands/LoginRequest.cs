using MediatR;

namespace PermissionApp.Application.Features.Auth;

/// <param name="Login">The user's email or username.</param>
public sealed record LoginRequest(string Login, string Password, Guid? TenantId = null) : IRequest<LoginOutcome>;