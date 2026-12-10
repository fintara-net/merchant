using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.WebApi.Authentication;
using PermissionApp.WebApi.Extensions;
using PermissionApp.WebApi.RateLimiting;

namespace PermissionApp.WebApi.Controllers;

/// <summary>The signed-in user changes their own password.</summary>
[Route("api/v1/me/password")]
[EnableRateLimiting(RateLimitPolicies.Login)]
public sealed class MePasswordController : DashboardControllerBase
{
    private readonly IMediator _mediator;
    private readonly IValidator<ChangePasswordBody> _validator;
    private readonly JwtSettings _jwtSettings;

    public MePasswordController(IMediator mediator, IValidator<ChangePasswordBody> validator, IOptions<JwtSettings> jwtOptions)
    {
        _mediator = mediator;
        _validator = validator;
        _jwtSettings = jwtOptions.Value;
    }

    /// <summary>
    /// Sets a new password, signs out every other device and returns a fresh access token for
    /// this one (the refresh cookie is replaced too).
    /// </summary>
    // The forced first password change comes before 2FA can be set up
    [StepUpExempt]
    [HttpPost]
    public async Task<IActionResult> Change(ChangePasswordBody body, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(_validator, body, cancellationToken) is { } invalid) return invalid;

        try
        {
            var result = await _mediator.Send(
                new ChangePasswordRequest(CallerId, User.GetTenantId(), body.CurrentPassword, body.NewPassword),
                cancellationToken);
            RefreshCookie.Set(Response, result.RefreshToken, _jwtSettings.RefreshTokenExpirationDays);
            return Ok(new AuthController.AccessTokenResponse(result.AccessToken, result.AccessTokenExpiresAt));
        }
        catch (UnauthorizedAccessException ex)
        {
            RefreshCookie.Delete(Response);
            return Unauthorized(new { message = ex.Message });
        }
    }
}
