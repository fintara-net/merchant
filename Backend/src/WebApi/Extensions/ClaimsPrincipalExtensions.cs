using System.Linq;
using System.Security.Claims;

namespace PermissionApp.WebApi.Extensions;

public static class ClaimsPrincipalExtensions
{
    public static Guid? GetUserId(this ClaimsPrincipal claimsPrincipal)
    {
        var userIdClaim = claimsPrincipal.FindFirst("userid");
        if (userIdClaim is null || !Guid.TryParse(userIdClaim.Value, out var userId))
        {
            return null;
        }
        return userId;
    }

    /// <summary>The refresh token (sign-in) this access token was issued with</summary>
    public static Guid? GetSessionId(this ClaimsPrincipal claimsPrincipal) =>
        Guid.TryParse(claimsPrincipal.FindFirst("session_id")?.Value, out var sessionId) ? sessionId : null;

    public static Guid? GetTenantId(this ClaimsPrincipal claimsPrincipal)
    {
        var tenantIdClaim = claimsPrincipal.FindFirst("tenant_id");
        if (tenantIdClaim is null || !Guid.TryParse(tenantIdClaim.Value, out var tenantId))
        {
            return null;
        }
        return tenantId;
    }

    public static IReadOnlyList<string> GetRoles(this ClaimsPrincipal claimsPrincipal)
    {
        return claimsPrincipal.FindAll("role").Select(c => c.Value).ToList();
    }
}
