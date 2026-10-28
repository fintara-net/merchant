using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Features.Auth;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.WebApi.Extensions;

namespace PermissionApp.WebApi.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
public sealed class AuthController : ControllerBase
{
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

            Response.Cookies.Append("refreshToken", result.RefreshToken, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Expires = DateTimeOffset.UtcNow.AddDays(_jwtSettings.RefreshTokenExpirationDays)
            });

            return Ok(new
            {
                accessToken = result.AccessToken,
                expiresAt = result.AccessTokenExpiresAt,
                userId = result.UserId,
                tenantId = result.TenantId,
                refreshToken = result.RefreshToken
            });
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (ForbiddenAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> RefreshToken(CancellationToken cancellationToken)
    {
        if (!Request.Cookies.TryGetValue("refreshToken", out var refreshToken))
        {
            return Unauthorized(new { message = "Refresh token is missing." });
        }

        try
        {
            var result = await _mediator.Send(new RefreshTokenRequest(refreshToken), cancellationToken);

            Response.Cookies.Append("refreshToken", result.RefreshToken, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Expires = DateTimeOffset.UtcNow.AddDays(_jwtSettings.RefreshTokenExpirationDays)
            });

            return Ok(new
            {
                accessToken = result.AccessToken,
                expiresAt = result.AccessTokenExpiresAt,
                userId = result.UserId,
                tenantId = result.TenantId,
                refreshToken = result.RefreshToken
            });
        }
        catch (UnauthorizedAccessException ex)
        {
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
    //         Response.Cookies.Append("refreshToken", result.RefreshToken, new CookieOptions
    //         {
    //             HttpOnly = true,
    //             Secure = true,
    //             SameSite = SameSiteMode.Strict,
    //             Expires = DateTimeOffset.UtcNow.AddDays(_jwtSettings.RefreshTokenExpirationDays)
    //         });
    //
    //         return Ok(new
    //         {
    //             accessToken = result.AccessToken,
    //             expiresAt = result.AccessTokenExpiresAt,
    //             userId = result.UserId,
    //             tenantId = result.TenantId,
    //             refreshToken = result.RefreshToken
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

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (!Request.Cookies.TryGetValue("refreshToken", out var refreshToken))
        {
            return Unauthorized(new { message = "Refresh token is missing." });
        }

        try
        {
            await _mediator.Send(new LogoutRequest(refreshToken), cancellationToken);

            Response.Cookies.Delete("refreshToken");

            return NoContent();
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { message = ex.Message });
        }
    }
}
