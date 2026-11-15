using PermissionApp.Application.Features.Authentication;

namespace PermissionApp.WebApi.Authentication;

/// <summary>
/// Limits what a session can do until the account is ready. Enforced here, so skipping the
/// page in the browser doesn't help:
/// - with a temporary password: only read /me, change the password and sign out;
/// - then, without 2FA set up: only read /me, set up 2FA and sign out.
/// </summary>
public static class SessionGate
{
    public const string PasswordChangeRequired = "password_change_required";
    public const string TwoFactorSetupRequired = "two_factor_setup_required";

    public static IApplicationBuilder UseSessionGate(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            var user = context.User;

            // One step at a time: the password first (2FA setup waits until it's done)
            if (user.HasClaim(AuthClaims.MustChangePassword, "true"))
            {
                if (!IsAllowed(request, "/api/v1/me/password"))
                {
                    await Refuse(context, "Change your password to continue.", PasswordChangeRequired);
                    return;
                }
            }
            else if (user.HasClaim(AuthClaims.TwoFactorSetupRequired, "true") && !IsAllowed(request, "/api/v1/me/2fa"))
            {
                await Refuse(context, "Set up two-factor authentication to continue.", TwoFactorSetupRequired);
                return;
            }
            await next();
        });

    private static Task Refuse(HttpContext context, string message, string code)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return context.Response.WriteAsJsonAsync(new { message, code });
    }

    private static bool IsAllowed(HttpRequest request, string section)
    {
        var path = request.Path;
        return !path.StartsWithSegments("/api")
            || path.StartsWithSegments("/api/v1/auth")
            || path.StartsWithSegments(section)
            || (HttpMethods.IsGet(request.Method) && path.Equals("/api/v1/me", StringComparison.OrdinalIgnoreCase));
    }
}
