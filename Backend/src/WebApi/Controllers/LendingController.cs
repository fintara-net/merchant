using Microsoft.AspNetCore.Mvc;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Lending;
using PermissionApp.WebApi.Extensions;

namespace PermissionApp.WebApi.Controllers;

/// <summary>Digital Lending: Fintara staff (super-admin) only until lending has a permission of its own</summary>
[Route("api/v1/lending")]
public sealed class LendingController(ILosClient los) : DashboardControllerBase
{
    [HttpGet("banks")]
    public async Task<IActionResult> Banks(CancellationToken cancellationToken)
    {
        if (!User.GetRoles().Contains(DashboardRoles.SuperAdmin)) return Forbid();
        return Ok(await los.GetBanksAsync(cancellationToken));
    }
}
