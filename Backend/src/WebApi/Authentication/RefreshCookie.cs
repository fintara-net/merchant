using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace PermissionApp.WebApi.Authentication;

/// <summary>
/// Where and how the refresh cookie is sent. Both have safe defaults; a server sets them in
/// the "RefreshCookie" section only when it needs to.
/// </summary>
public sealed class RefreshCookieSettings
{
    public const string SectionName = "RefreshCookie";

    /// <summary>
    /// <c>Always</c> (the default): the cookie is HTTPS-only, so signing in needs HTTPS.
    /// <c>SameAsRequest</c>: HTTPS-only when the request came over HTTPS, a plain cookie over
    /// http, so a server reachable both ways (e.g. UAT) works on both. Over http the session can
    /// be read on the network. <c>None</c> is refused.
    /// </summary>
    public CookieSecurePolicy SecurePolicy { get; set; } = CookieSecurePolicy.Always;

    /// <summary>
    /// The path the browser sees for the auth endpoints. Behind a proxy that adds a prefix,
    /// e.g. /merchant/, this must include it (/merchant/api/v1/auth) or the cookie is never sent back.
    /// </summary>
    public string Path { get; set; } = "/api/v1/auth";
}

/// <summary>
/// The refresh token lives only in this httpOnly cookie, which scripts can't read, and the
/// browser sends it only to the auth endpoints.
/// </summary>
public static class RefreshCookie
{
    public const string Name = "refreshToken";

    public static void Set(HttpResponse response, string refreshToken, int expirationDays) =>
        response.Cookies.Append(Name, refreshToken, Options(response, DateTimeOffset.UtcNow.AddDays(expirationDays)));

    public static void Delete(HttpResponse response) =>
        response.Cookies.Delete(Name, Options(response, expires: null));

    private static CookieOptions Options(HttpResponse response, DateTimeOffset? expires)
    {
        var settings = response.HttpContext.RequestServices
            .GetRequiredService<IOptions<RefreshCookieSettings>>().Value;
        return new CookieOptions
        {
            HttpOnly = true,
            // Behind nginx, IsHttps comes from X-Forwarded-Proto (UseForwardedHeaders)
            Secure = settings.SecurePolicy == CookieSecurePolicy.Always
                || (settings.SecurePolicy == CookieSecurePolicy.SameAsRequest && response.HttpContext.Request.IsHttps),
            SameSite = SameSiteMode.Strict,
            Path = settings.Path,
            Expires = expires
        };
    }
}
