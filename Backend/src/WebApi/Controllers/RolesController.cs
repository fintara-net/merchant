using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PermissionApp.Application.Features.Roles;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Authorization;
using PermissionApp.WebApi.Extensions;

namespace PermissionApp.WebApi.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/[controller]")]
public sealed class RolesController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly IValidator<CreateRoleRequestDto> _createRoleRequestValidator;
    private readonly IValidator<UpdateRoleRequest> _updateRoleRequestValidator;

    public RolesController(
        IMediator mediator,
        IValidator<CreateRoleRequestDto> createRoleRequestValidator,
        IValidator<UpdateRoleRequest> updateRoleRequestValidator)
    {
        _mediator = mediator;
        _createRoleRequestValidator = createRoleRequestValidator;
        _updateRoleRequestValidator = updateRoleRequestValidator;
    }

    [RequirePermission("role", PermissionAction.Create)]
    [HttpPost]
    public async Task<IActionResult> CreateRole(CreateRoleRequestDto request, CancellationToken cancellationToken)
    {
        var validationResult = await _createRoleRequestValidator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            foreach (var error in validationResult.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        // TenantId and IsSystemRole are derived from the caller's own claims, never the
        // request body: a system-scoped caller (no tenant_id claim) creates a system role,
        // a tenant-scoped caller creates a role in their own tenant - never anyone else's.
        var callerTenantId = User.GetTenantId();
        var isSystemRole = callerTenantId is null;
        var command = new CreateRoleCommand(callerTenantId, request.Name, request.Code, request.Description, isSystemRole);
        var id = await _mediator.Send(command, cancellationToken);

        return CreatedAtAction(nameof(GetRoleById), new { id }, null);
    }

    [RequirePermission("role", PermissionAction.Read)]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetRoleById(Guid id, CancellationToken cancellationToken)
    {
        var role = await _mediator.Send(new GetRoleByIdQuery(id), cancellationToken);
        return role is null ? NotFound() : Ok(role);
    }

    [RequirePermission("role", PermissionAction.Read)]
    [HttpGet]
    public async Task<IActionResult> ListRoles([FromQuery] Guid? tenantId, CancellationToken cancellationToken)
    {
        var callerTenantId = User.GetTenantId();

        if (callerTenantId is not null)
        {
            if (tenantId is not null && tenantId != callerTenantId)
            {
                return Forbid();
            }

            // Regular user omitted tenantId - default to their own tenant rather than
            // rejecting, so "list my roles" works without them having to know their own id.
            tenantId = callerTenantId;
        }

        var roles = await _mediator.Send(new ListRolesQuery(tenantId), cancellationToken);
        return Ok(roles);
    }

    [RequirePermission("role", PermissionAction.Update)]
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> UpdateRole(Guid id, UpdateRoleRequest request, CancellationToken cancellationToken)
    {
        var validationResult = await _updateRoleRequestValidator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            foreach (var error in validationResult.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var found = await _mediator.Send(new UpdateRoleCommand(id, request.Name, request.Description), cancellationToken);
        return found ? NoContent() : NotFound();
    }

    [RequirePermission("role", PermissionAction.Delete)]
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteRole(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var found = await _mediator.Send(new DeleteRoleCommand(id), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [RequirePermission("role", PermissionAction.Update)]
    [HttpPost("{id:guid}/activate")]
    public async Task<IActionResult> ActivateRole(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var found = await _mediator.Send(new ChangeRoleStatusCommand(id, IsActive: true), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [RequirePermission("role", PermissionAction.Update)]
    [HttpPost("{id:guid}/deactivate")]
    public async Task<IActionResult> DeactivateRole(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var found = await _mediator.Send(new ChangeRoleStatusCommand(id, IsActive: false), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [RequirePermission("role", PermissionAction.Read)]
    [HttpGet("{id:guid}/permissions")]
    public async Task<IActionResult> GetRolePermissions(Guid id, CancellationToken cancellationToken)
    {
        var grants = await _mediator.Send(new GetRolePermissionsQuery(id), cancellationToken);
        return Ok(grants);
    }

    // actions is a PermissionAction bitmask, e.g. ?actions=Create,Read or ?actions=3 - the bits
    // being granted, not a single named permission. Merges into the role's existing grant for
    // this resource rather than requiring it be absent first (chmod +r semantics).
    [RequirePermission("role", PermissionAction.Update)]
    [HttpPost("{id:guid}/permissions/{permissionId:guid}")]
    public async Task<IActionResult> AssignPermission(Guid id, Guid permissionId, [FromQuery] PermissionAction actions, CancellationToken cancellationToken)
    {
        try
        {
            await _mediator.Send(new AssignPermissionToRoleCommand(id, permissionId, actions), cancellationToken);
            return StatusCode(StatusCodes.Status201Created);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    // Clears only the bits named in actions (chmod -r semantics) - the grant row is only
    // deleted entirely once its mask drops to None.
    [RequirePermission("role", PermissionAction.Update)]
    [HttpDelete("{id:guid}/permissions/{permissionId:guid}")]
    public async Task<IActionResult> RemovePermission(Guid id, Guid permissionId, [FromQuery] PermissionAction actions, CancellationToken cancellationToken)
    {
        try
        {
            var found = await _mediator.Send(new RemovePermissionFromRoleCommand(id, permissionId, actions), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }
}
