using Microsoft.AspNetCore.Http;
using PermissionApp.WebApi.Authentication;

namespace PermissionApp.Tests.Authentication;

/// <summary>What a session with a temporary password may still reach.</summary>
public sealed class SessionGateTests
{
    private static bool Allowed(string method, string path)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = path;
        return SessionGate.AllowsBeforePasswordChange(context.Request);
    }

    [Theory]
    [InlineData("GET", "/api/v1/me")]
    [InlineData("POST", "/api/v1/me/password")]
    [InlineData("POST", "/api/v1/auth/logout")]
    [InlineData("POST", "/api/v1/auth/refresh")]
    // The dashboard reads the public config on every page, this one included (found by the E2E run)
    [InlineData("GET", "/api/v1/config")]
    public void Reaches_what_the_password_change_page_needs(string method, string path) =>
        Assert.True(Allowed(method, path));

    [Theory]
    [InlineData("GET", "/api/v1/users")]
    [InlineData("POST", "/api/v1/users")]
    [InlineData("POST", "/api/v1/me/2fa/setup")]
    [InlineData("POST", "/api/v1/config")]
    [InlineData("GET", "/api/v1/configuration")]
    public void Nothing_else(string method, string path) =>
        Assert.False(Allowed(method, path));
}
