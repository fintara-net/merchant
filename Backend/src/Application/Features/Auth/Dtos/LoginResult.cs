namespace PermissionApp.Application.Features.Auth;

public sealed record LoginResult(string AccessToken, string RefreshToken, DateTime AccessTokenExpiresAt, Guid UserId, Guid? TenantId);
