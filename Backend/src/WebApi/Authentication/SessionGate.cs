using PermissionApp.Application.Features.Authentication;

namespace PermissionApp.WebApi.Authentication;

/// <summary>
/// Limits what a session can do while the user still has a temporary password: only read /me,
/// change the password and sign out. Enforced here, so skipping the page in the browser doesn't
/// help. (2FA is no longer forced here: changes need a recent 2FA check instead, see StepUpFilter.)
/// </summary>
public static class SessionGate
{
    public const string PasswordChangeRequired = "password_change_required";

    public static IApplicationBuilder UseSessionGate(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            var user = context.User;

            if (user.HasClaim(AuthClaims.MustChangePassword, "true") && !AllowsBeforePasswordChange(request))
            {
                await Refuse(context, "Change your password to continue.", PasswordChangeRequired);
                return;
            }
            await next();
        });

    private static Task Refuse(HttpContext context, string message, string code)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return context.Response.WriteAsJsonAsync(new { message, code });
    }

    /// <summary>Signing in and out, reading /me and the public config, changing the password</summary>
    public static bool AllowsBeforePasswordChange(HttpRequest request)
    {
        var path = request.Path;
        var get = HttpMethods.IsGet(request.Method);
        return !path.StartsWithSegments("/api")
            || path.StartsWithSegments("/api/v1/auth")
            || path.StartsWithSegments("/api/v1/me/password")
            || (get && path.Equals("/api/v1/me", StringComparison.OrdinalIgnoreCase))
            // Public anyway; every dashboard page reads it
            || (get && path.Equals("/api/v1/config", StringComparison.OrdinalIgnoreCase));
    }
}
