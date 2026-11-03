namespace PermissionApp.WebApi.Authentication;

/// <summary>
/// The refresh token lives only in this httpOnly cookie, which scripts can't read, and the
/// browser sends it only to the /api/v1/auth endpoints.
/// </summary>
public static class RefreshCookie
{
    public const string Name = "refreshToken";
    private const string Path = "/api/v1/auth";

    public static void Set(HttpResponse response, string refreshToken, int expirationDays) =>
        response.Cookies.Append(Name, refreshToken, Options(DateTimeOffset.UtcNow.AddDays(expirationDays)));

    public static void Delete(HttpResponse response) =>
        response.Cookies.Delete(Name, Options(expires: null));

    private static CookieOptions Options(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = Path,
        Expires = expires
    };
}
