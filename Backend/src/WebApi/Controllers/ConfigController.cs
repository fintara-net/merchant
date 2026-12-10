using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PermissionApp.Application.Features.Authentication.TwoFactor;

namespace PermissionApp.WebApi.Controllers;

/// <summary>What the dashboard needs to know about this server before anyone signs in.</summary>
public sealed record PublicConfig(bool TwoFactorEnabled);

[ApiController]
[Route("api/v1/config")]
[AllowAnonymous]
public sealed class ConfigController(TwoFactorPolicy twoFactor) : ControllerBase
{
    /// <summary>Public: nothing here is secret. With 2FA off the dashboard shows no 2FA screens.</summary>
    [HttpGet]
    public IActionResult Get() => Ok(new PublicConfig(twoFactor.Enabled));
}
