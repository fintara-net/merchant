using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.WebApi.Authentication;
using PermissionApp.WebApi.Extensions;
using PermissionApp.WebApi.RateLimiting;

namespace PermissionApp.WebApi.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
[EnableRateLimiting(RateLimitPolicies.Auth)]
// Signing in, refreshing and signing out come before any 2FA check
[StepUpExempt]
public sealed class AuthController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly IValidator<LoginRequest> _loginRequestValidator;
    private readonly IValidator<TwoFactorLoginRequest> _twoFactorValidator;
    private readonly JwtSettings _jwtSettings;

    public AuthController(
        IMediator mediator,
        IValidator<LoginRequest> loginRequestValidator,
        IValidator<TwoFactorLoginRequest> twoFactorValidator,
        IOptions<JwtSettings> jwtOptions)
    {
        _mediator = mediator;
        _loginRequestValidator = loginRequestValidator;
        _twoFactorValidator = twoFactorValidator;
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
            var outcome = await _mediator.Send(request, cancellationToken);
            if (outcome.Challenge is { } challenge)
            {
                // No session yet: the code step comes next
                return Ok(new TwoFactorRequiredResponse(true, challenge.Ticket, challenge.ExpiresAt));
            }
            var result = outcome.Session!;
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

    /// <summary>
    /// Second sign-in step for users with 2FA: the ticket from /login plus the code from the
    /// authenticator app, or a recovery code. Wrong codes come back as field errors.
    /// </summary>
    [HttpPost("login/2fa")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<IActionResult> LoginTwoFactor(TwoFactorLoginRequest request, CancellationToken cancellationToken)
    {
        var validation = await _twoFactorValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            var errors = validation.Errors
                .GroupBy(e => char.ToLowerInvariant(e.PropertyName[0]) + e.PropertyName[1..])
                .ToDictionary(g => g.Key, g => g.First().ErrorMessage);
            return BadRequest(new { message = "Some fields are not valid.", errors });
        }

        try
        {
            var result = await _mediator.Send(request, cancellationToken);
            SetRefreshCookie(result.RefreshToken);
            return Ok(new AccessTokenResponse(result.AccessToken, result.AccessTokenExpiresAt));
        }
        catch (FieldErrorsException ex)
        {
            return BadRequest(new { message = ex.Message, errors = ex.FieldErrors });
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { message = ex.Message });
        }
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> RefreshToken(CancellationToken cancellationToken)
    {
        if (!Request.Cookies.TryGetValue(RefreshCookie.Name, out var refreshToken))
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
        if (Request.Cookies.TryGetValue(RefreshCookie.Name, out var refreshToken))
        {
            await _mediator.Send(new LogoutRequest(refreshToken), cancellationToken);
        }

        DeleteRefreshCookie();
        return NoContent();
    }

    private void SetRefreshCookie(string refreshToken) =>
        RefreshCookie.Set(Response, refreshToken, _jwtSettings.RefreshTokenExpirationDays);

    private void DeleteRefreshCookie() => RefreshCookie.Delete(Response);

    public sealed record AccessTokenResponse(string AccessToken, DateTime ExpiresAt);

    public sealed record TwoFactorRequiredResponse(bool TwoFactorRequired, string Ticket, DateTime TicketExpiresAt);
}
