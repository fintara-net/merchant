using PermissionApp.Application.Features.Auth;

namespace PermissionApp.WebApi.Authentication;

/// <summary>
/// While a user still has a temporary password, the API only lets them read /me, change
/// their password and sign out. Enforced here so skipping the page in the browser doesn't help.
/// </summary>
public static class PasswordChangeGate
{
    public const string ErrorCode = "password_change_required";

    public static IApplicationBuilder UsePasswordChangeGate(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (context.User.HasClaim(AuthClaims.MustChangePassword, "true") && !IsAllowed(context.Request))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new
                {
                    message = "Change your password to continue.",
                    code = ErrorCode
                });
                return;
            }
            await next();
        });

    private static bool IsAllowed(HttpRequest request)
    {
        var path = request.Path;
        return !path.StartsWithSegments("/api")
            || path.StartsWithSegments("/api/v1/auth")
            || path.StartsWithSegments("/api/v1/me/password")
            || (HttpMethods.IsGet(request.Method) && path.Equals("/api/v1/me", StringComparison.OrdinalIgnoreCase));
    }
}
