using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Authentication;

public interface IJwtTokenGenerator
{
    string GenerateAccessToken(User user, Guid? tenantId, Guid sessionId, IReadOnlyList<string> roleCodes);

    /// <summary>
    /// A ticket for the code step of sign-in. It is signed for a different audience than
    /// access tokens, so neither can be used as the other.
    /// </summary>
    string GenerateTwoFactorTicket(Guid userId, Guid? tenantId, DateTime expiresAt);

    /// <summary>The ticket's contents, or null if it is forged, for another purpose, or expired.</summary>
    TwoFactorTicket? ReadTwoFactorTicket(string ticket, DateTime utcNow);
}
