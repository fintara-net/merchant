using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.WebApi.Authentication;
using PermissionApp.WebApi.Extensions;
using PermissionApp.WebApi.RateLimiting;

namespace PermissionApp.WebApi.Controllers;

/// <summary>The signed-in user's own two-factor authentication.</summary>
[Route("api/v1/me/2fa")]
public sealed class MeTwoFactorController : DashboardControllerBase
{
    private readonly TwoFactorService _twoFactor;
    private readonly IValidator<ConfirmTwoFactorBody> _confirmValidator;
    private readonly IValidator<RegenerateRecoveryCodesBody> _regenerateValidator;
    private readonly JwtSettings _jwtSettings;

    public MeTwoFactorController(
        TwoFactorService twoFactor,
        IValidator<ConfirmTwoFactorBody> confirmValidator,
        IValidator<RegenerateRecoveryCodesBody> regenerateValidator,
        IOptions<JwtSettings> jwtOptions)
    {
        _twoFactor = twoFactor;
        _confirmValidator = confirmValidator;
        _regenerateValidator = regenerateValidator;
        _jwtSettings = jwtOptions.Value;
    }

    [HttpGet]
    public Task<IActionResult> Status(CancellationToken cancellationToken) =>
        SignedIn(async () => Ok(await _twoFactor.GetStatusAsync(CallerId, cancellationToken)));

    /// <summary>A new secret and QR link. Nothing changes until a code is confirmed.</summary>
    [HttpPost("setup")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public Task<IActionResult> Setup(CancellationToken cancellationToken) =>
        SignedIn(async () => Ok(await _twoFactor.BeginSetupAsync(CallerId, User.GetTenantId(), cancellationToken)));

    /// <summary>
    /// Turns 2FA on with the first code from the app. Returns a fresh access token (the
    /// refresh cookie is replaced too) and the recovery codes, shown this once.
    /// </summary>
    [HttpPost("confirm")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<IActionResult> Confirm(ConfirmTwoFactorBody body, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(_confirmValidator, body, cancellationToken) is { } invalid) return invalid;
        return await SignedIn(async () =>
        {
            var result = await _twoFactor.ConfirmSetupAsync(CallerId, User.GetTenantId(), body.Code, cancellationToken);
            RefreshCookie.Set(Response, result.Session.RefreshToken, _jwtSettings.RefreshTokenExpirationDays);
            return Ok(new TwoFactorEnabledResponse(result.Session.AccessToken, result.Session.AccessTokenExpiresAt, result.RecoveryCodes));
        });
    }

    /// <summary>Replaces every recovery code. Needs the password and a current code.</summary>
    [HttpPost("recovery-codes")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<IActionResult> RegenerateRecoveryCodes(RegenerateRecoveryCodesBody body, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(_regenerateValidator, body, cancellationToken) is { } invalid) return invalid;
        return await SignedIn(async () =>
            Ok(new RecoveryCodesResponse(await _twoFactor.RegenerateRecoveryCodesAsync(CallerId, User.GetTenantId(), body, cancellationToken))));
    }

    /// <summary>A session that has ended (or was just signed out for too many wrong attempts) gets a 401.</summary>
    private async Task<IActionResult> SignedIn(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (UnauthorizedAccessException ex)
        {
            RefreshCookie.Delete(Response);
            return Unauthorized(new { message = ex.Message });
        }
    }

    public sealed record TwoFactorEnabledResponse(string AccessToken, DateTime ExpiresAt, IReadOnlyList<string> RecoveryCodes);

    public sealed record RecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes);
}
