using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Features.Auth;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.WebApi.Extensions;
using PermissionApp.WebApi.RateLimiting;

namespace PermissionApp.WebApi.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
[EnableRateLimiting(RateLimitPolicies.Auth)]
public sealed class AuthController : ControllerBase
{
    // The refresh token lives only in this httpOnly cookie, which scripts can't read, and the
    // browser sends it only to the auth endpoints below.
    private const string RefreshCookieName = "refreshToken";
    private const string RefreshCookiePath = "/api/v1/auth";

    private readonly IMediator _mediator;
    private readonly IValidator<LoginRequest> _loginRequestValidator;
    private readonly JwtSettings _jwtSettings;

    public AuthController(IMediator mediator, IValidator<LoginRequest> loginRequestValidator, IOptions<JwtSettings> jwtOptions)
    {
        _mediator = mediator;
        _loginRequestValidator = loginRequestValidator;
        _jwtSettings = jwtOptions.Value;
    }

    [HttpPost("login")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var validationResult = await _loginRequestValidator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            foreach (var error in validationResult.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        try
        {
            var result = await _mediator.Send(request, cancellationToken);
            SetRefreshCookie(result.RefreshToken);
            return Ok(new AccessTokenResponse(result.AccessToken, result.AccessTokenExpiresAt));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { message = ex.Message });
        }
        catch (ForbiddenAccessException)
        {
            return Unauthorized(new { message = LoginHandler.InvalidCredentialsMessage });
        }
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> RefreshToken(CancellationToken cancellationToken)
    {
        if (!Request.Cookies.TryGetValue(RefreshCookieName, out var refreshToken))
        {
            return Unauthorized(new { message = "Refresh token is missing." });
        }

        try
        {
            var result = await _mediator.Send(new RefreshTokenRequest(refreshToken), cancellationToken);
            SetRefreshCookie(result.RefreshToken);
            return Ok(new AccessTokenResponse(result.AccessToken, result.AccessTokenExpiresAt));
        }
        catch (UnauthorizedAccessException ex)
        {
            DeleteRefreshCookie();
            return Unauthorized(new { message = ex.Message });
        }
    }

    // Disabled for now — multi-tenant membership per user isn't in use yet.
    // [Authorize]
    // [HttpPost("switch-tenant/{tenantId:guid}")]
    // public async Task<IActionResult> SwitchTenant(Guid tenantId, CancellationToken cancellationToken)
    // {
    //     var userId = User.GetUserId();
    //     if (userId is null)
    //     {
    //         return Unauthorized();
    //     }
    //
    //     if (!Request.Cookies.TryGetValue("refreshToken", out var refreshToken))
    //     {
    //         return Unauthorized(new { message = "Refresh token is missing." });
    //     }
    //
    //     try
    //     {
    //         var result = await _mediator.Send(new SwitchTenantRequest(userId.Value, tenantId, refreshToken), cancellationToken);
    //
    //         SetRefreshCookie(result.RefreshToken);
    //
    //         return Ok(new
    //         {
    //             accessToken = result.AccessToken,
    //             expiresAt = result.AccessTokenExpiresAt,
    //             userId = result.UserId,
    //             tenantId = result.TenantId
    //         });
    //     }
    //     catch (UnauthorizedAccessException ex)
    //     {
    //         return Unauthorized(new { message = ex.Message });
    //     }
    //     catch (ForbiddenAccessException)
    //     {
    //         return Forbid();
    //     }
    // }

    /// <summary>Always succeeds, so a stale or missing cookie never traps the user in a signed-in state.</summary>
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (Request.Cookies.TryGetValue(RefreshCookieName, out var refreshToken))
        {
            await _mediator.Send(new LogoutRequest(refreshToken), cancellationToken);
        }

        DeleteRefreshCookie();
        return NoContent();
    }

    private void SetRefreshCookie(string refreshToken) =>
        Response.Cookies.Append(RefreshCookieName, refreshToken, RefreshCookieOptions(
            DateTimeOffset.UtcNow.AddDays(_jwtSettings.RefreshTokenExpirationDays)));

    private void DeleteRefreshCookie() =>
        Response.Cookies.Delete(RefreshCookieName, RefreshCookieOptions(expires: null));

    private static CookieOptions RefreshCookieOptions(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = RefreshCookiePath,
        Expires = expires
    };

    public sealed record AccessTokenResponse(string AccessToken, DateTime ExpiresAt);
}
