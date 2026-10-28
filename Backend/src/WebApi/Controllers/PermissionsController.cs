using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PermissionApp.Application.Features.Permissions;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Authorization;
using PermissionApp.WebApi.Extensions;

namespace PermissionApp.WebApi.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/[controller]")]
public sealed class PermissionsController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly IValidator<CreatePermissionRequestDto> _createPermissionRequestValidator;

    public PermissionsController(IMediator mediator, IValidator<CreatePermissionRequestDto> createPermissionRequestValidator)
    {
        _mediator = mediator;
        _createPermissionRequestValidator = createPermissionRequestValidator;
    }

    [RequirePermission("permission", PermissionAction.Create)]
    [HttpPost]
    public async Task<IActionResult> CreatePermission(CreatePermissionRequestDto request, CancellationToken cancellationToken)
    {
        var validationResult = await _createPermissionRequestValidator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            foreach (var error in validationResult.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        // IsSystemPermission is derived from the caller's own scope, never the request body -
        // only a system-scoped caller (no tenant_id claim) can mark a permission as system-level.
        var isSystemPermission = User.GetTenantId() is null;
        var command = new CreatePermissionCommand(request.Code, request.Name, request.Module, request.Description, isSystemPermission);
        var id = await _mediator.Send(command, cancellationToken);

        return CreatedAtAction(nameof(GetPermissionById), new { id }, null);
    }

    [RequirePermission("permission", PermissionAction.Read)]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetPermissionById(Guid id, CancellationToken cancellationToken)
    {
        var permission = await _mediator.Send(new GetPermissionByIdQuery(id), cancellationToken);
        return permission is null ? NotFound() : Ok(permission);
    }

    [RequirePermission("permission", PermissionAction.Read)]
    [HttpGet]
    public async Task<IActionResult> ListPermissions(CancellationToken cancellationToken)
    {
        var permissions = await _mediator.Send(new ListPermissionsQuery(), cancellationToken);
        return Ok(permissions);
    }

    [RequirePermission("permission", PermissionAction.Read)]
    [HttpGet("modules")]
    public async Task<IActionResult> GetPermissionModules(CancellationToken cancellationToken)
    {
        var modules = await _mediator.Send(new GetPermissionModulesQuery(), cancellationToken);
        return Ok(modules);
    }

    [RequirePermission("permission", PermissionAction.Delete)]
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeletePermission(Guid id, CancellationToken cancellationToken)
    {
        var found = await _mediator.Send(new DeletePermissionCommand(id), cancellationToken);
        return found ? NoContent() : NotFound();
    }

    [RequirePermission("permission", PermissionAction.Update)]
    [HttpPost("{id:guid}/activate")]
    public async Task<IActionResult> ActivatePermission(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var found = await _mediator.Send(new ChangePermissionStatusCommand(id, IsActive: true), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [RequirePermission("permission", PermissionAction.Update)]
    [HttpPost("{id:guid}/deactivate")]
    public async Task<IActionResult> DeactivatePermission(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var found = await _mediator.Send(new ChangePermissionStatusCommand(id, IsActive: false), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }
}
