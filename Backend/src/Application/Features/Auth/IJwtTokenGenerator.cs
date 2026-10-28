using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Auth;

public interface IJwtTokenGenerator
{
    string GenerateAccessToken(User user, Guid? tenantId, Guid sessionId, IReadOnlyList<string> roleCodes);
}