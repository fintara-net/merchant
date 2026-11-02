using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Me;

namespace PermissionApp.WebApi.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public sealed class MeController : ControllerBase
{
    private readonly IMediator _mediator;

    public MeController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpGet]
    public async Task<IActionResult> GetMe(CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId))
        {
            return Unauthorized();
        }

        var tenantId = GetCurrentTenantId();
        try
        {
            var result = await _mediator.Send(new GetMeQuery(userId, tenantId), cancellationToken);
            return result is null ? Unauthorized() : Ok(result);
        }
        catch (ForbiddenAccessException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = ex.Message });
        }
    }

    [HttpGet("permissions")]
    public async Task<IActionResult> GetMyPermissions(CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId))
        {
            return Unauthorized();
        }

        var tenantId = GetCurrentTenantId();
        var result = await _mediator.Send(new GetMyPermissionsQuery(userId, tenantId), cancellationToken);
        return Ok(result);
    }

    [HttpGet("branches")]
    public async Task<IActionResult> GetMyBranches(CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId))
        {
            return Unauthorized();
        }

        var tenantId = GetCurrentTenantId();
        var result = await _mediator.Send(new GetMyBranchesQuery(userId, tenantId), cancellationToken);
        return Ok(result);
    }

    [HttpGet("menus")]
    public async Task<IActionResult> GetMyMenus(CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId))
        {
            return Unauthorized();
        }

        var tenantId = GetCurrentTenantId();
        var result = await _mediator.Send(new GetMyMenusQuery(userId, tenantId), cancellationToken);
        return Ok(result);
    }

    private bool TryGetCurrentUserId(out Guid userId)
    {
        var value = User.FindFirst("userid")?.Value;
        return Guid.TryParse(value, out userId);
    }

    private Guid? GetCurrentTenantId()
    {
        var value = User.FindFirst("tenant_id")?.Value;
        return Guid.TryParse(value, out var tenantId) ? tenantId : null;
    }
}
