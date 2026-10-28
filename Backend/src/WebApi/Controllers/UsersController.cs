using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Authorization;
using PermissionApp.WebApi.Extensions;

namespace PermissionApp.WebApi.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/[controller]")]
public sealed class UsersController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly IValidator<CreateUserRequestDto> _createUserRequestValidator;
    private readonly IValidator<UpdateUserRequest> _updateUserRequestValidator;

    public UsersController(
        IMediator mediator,
        IValidator<CreateUserRequestDto> createUserRequestValidator,
        IValidator<UpdateUserRequest> updateUserRequestValidator)
    {
        _mediator = mediator;
        _createUserRequestValidator = createUserRequestValidator;
        _updateUserRequestValidator = updateUserRequestValidator;
    }

    [RequirePermission("user", PermissionAction.Create)]
    [HttpPost]
    public async Task<IActionResult> CreateUser(CreateUserRequestDto request, CancellationToken cancellationToken)
    {
        var validationResult = await _createUserRequestValidator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            foreach (var error in validationResult.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var command = new CreateUserCommand(request.Username, request.Email, request.Password, request.FirstName, request.LastName, request.PhoneNumber);
        var id = await _mediator.Send(command, cancellationToken);

        return CreatedAtAction(nameof(GetUserById), new { id }, null);
    }

    [RequirePermission("user", PermissionAction.Read)]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetUserById(Guid id, CancellationToken cancellationToken)
    {
        var callerTenantId = User.GetTenantId();
        try
        {
            var user = await _mediator.Send(new GetUserByIdQuery(id, callerTenantId), cancellationToken);
            return user is null ? NotFound() : Ok(user);
        }
        catch (ForbiddenAccessException)
        {
            return Forbid();
        }
    }

    [RequirePermission("user", PermissionAction.Read)]
    [HttpGet]
    public async Task<IActionResult> ListUsers(CancellationToken cancellationToken)
    {
        var callerTenantId = User.GetTenantId();
        var users = await _mediator.Send(new ListUsersQuery(callerTenantId), cancellationToken);
        return Ok(users);
    }

    [RequirePermission("user", PermissionAction.Update)]
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> UpdateUser(Guid id, UpdateUserRequest request, CancellationToken cancellationToken)
    {
        var validationResult = await _updateUserRequestValidator.ValidateAsync(request, cancellationToken);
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
            var found = await _mediator.Send(new UpdateUserCommand(id, request.Email, request.FirstName, request.LastName, request.PhoneNumber), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [RequirePermission("user", PermissionAction.Delete)]
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteUser(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var found = await _mediator.Send(new DeleteUserCommand(id, User.GetUserId()!.Value), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [RequirePermission("user", PermissionAction.Update)]
    [HttpPost("{id:guid}/unlock")]
    public async Task<IActionResult> UnlockUser(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var found = await _mediator.Send(new UnlockUserCommand(id), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [RequirePermission("user", PermissionAction.Update)]
    [HttpPost("{id:guid}/suspend")]
    public async Task<IActionResult> SuspendUser(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var found = await _mediator.Send(new ChangeUserStatusCommand(id, UserStatus.Suspended, User.GetUserId()!.Value), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [RequirePermission("user", PermissionAction.Update)]
    [HttpPost("{id:guid}/activate")]
    public async Task<IActionResult> ActivateUser(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var found = await _mediator.Send(new ChangeUserStatusCommand(id, UserStatus.Active, User.GetUserId()!.Value), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [RequirePermission("user", PermissionAction.Update)]
    [HttpPost("{id:guid}/deactivate")]
    public async Task<IActionResult> DeactivateUser(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var found = await _mediator.Send(new ChangeUserStatusCommand(id, UserStatus.Deactivated, User.GetUserId()!.Value), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    // --- Role assignment (tenant-scoped) ---

    [RequirePermission("user", PermissionAction.Update)]
    [HttpGet("{id:guid}/tenants/{tenantId:guid}/roles")]
    public async Task<IActionResult> GetUserRoles(Guid id, Guid tenantId, CancellationToken cancellationToken)
    {
        var roleIds = await _mediator.Send(new GetUserRolesQuery(id, tenantId), cancellationToken);
        return Ok(roleIds);
    }

    [RequirePermission("user", PermissionAction.Update)]
    [HttpPost("{id:guid}/tenants/{tenantId:guid}/roles/{roleId:guid}")]
    public async Task<IActionResult> AssignRole(Guid id, Guid tenantId, Guid roleId, CancellationToken cancellationToken)
    {
        try
        {
            var callerTenantId = User.GetTenantId();
            if (callerTenantId is not null && callerTenantId != tenantId)
            {
                return Forbid();
            }
            await _mediator.Send(new AssignRoleToUserCommand(id, tenantId, roleId), cancellationToken);
            return StatusCode(StatusCodes.Status201Created);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [RequirePermission("user", PermissionAction.Update)]
    [HttpDelete("{id:guid}/tenants/{tenantId:guid}/roles/{roleId:guid}")]
    public async Task<IActionResult> RemoveRole(Guid id, Guid tenantId, Guid roleId, CancellationToken cancellationToken)
    {
        var callerTenantId = User.GetTenantId();
        if (callerTenantId is not null && callerTenantId != tenantId)
        {
            return Forbid();
        }

        try
        {
            var found = await _mediator.Send(new RemoveRoleFromUserCommand(id, tenantId, roleId), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    // --- Role assignment (system-wide, for system roles like Super Admin) ---
    //
    // TODO (all three actions below - Super-Admin-only, decided explicitly, stricter than a
    // permission check): granting/revoking/listing a SYSTEM role (which includes Super Admin
    // itself) should require the CALLER to already be a Super Admin - i.e. their own token has
    // no tenant_id - regardless of whether they happen to hold user.update. A regular Tenant
    // Admin must never be able to grant platform-wide access through these endpoints, even if
    // permission checks alone would technically allow it. Add this guard at the top of each:
    //   if (User.GetTenantId() is not null) return Forbid();
    // Then still add [RequirePermission("user", PermissionAction.Update)] on top of that - both checks apply.

    [RequirePermission("user", PermissionAction.Update)]
    [HttpGet("{id:guid}/roles")]
    public async Task<IActionResult> GetSystemUserRoles(Guid id, CancellationToken cancellationToken)
    {
        if (User.GetTenantId() is not null)
        {
            return Forbid();
        }

        var roleIds = await _mediator.Send(new GetSystemUserRolesQuery(id), cancellationToken);
        return Ok(roleIds);
    }

    [RequirePermission("user", PermissionAction.Update)]
    [HttpPost("{id:guid}/roles/{roleId:guid}")]
    public async Task<IActionResult> AssignSystemRole(Guid id, Guid roleId, CancellationToken cancellationToken)
    {
        if (User.GetTenantId() is not null)
        {
            return Forbid();
        }

        try
        {
            await _mediator.Send(new AssignRoleToUserCommand(id, null, roleId), cancellationToken);
            return StatusCode(StatusCodes.Status201Created);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [RequirePermission("user", PermissionAction.Update)]
    [HttpDelete("{id:guid}/roles/{roleId:guid}")]
    public async Task<IActionResult> RemoveSystemRole(Guid id, Guid roleId, CancellationToken cancellationToken)
    {
        if (User.GetTenantId() is not null)
        {
            return Forbid();
        }

        try
        {
            var found = await _mediator.Send(new RemoveRoleFromUserCommand(id, null, roleId), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    // --- Branch assignment ---

    [HttpGet("{id:guid}/branches")]
    public async Task<IActionResult> GetUserBranches(Guid id, CancellationToken cancellationToken)
    {
        var callerTenantId = User.GetTenantId();
        var branchIds = await _mediator.Send(new GetUserBranchesQuery(id, callerTenantId), cancellationToken);
        return Ok(branchIds);
    }

    [RequirePermission("user", PermissionAction.Update)]
    [HttpPost("{id:guid}/tenants/{tenantId:guid}/branches/{branchId:guid}")]
    public async Task<IActionResult> AssignBranch(Guid id, Guid tenantId, Guid branchId, CancellationToken cancellationToken)
    {
        var callerTenantId = User.GetTenantId();
        if (callerTenantId is not null && callerTenantId != tenantId)
        {
            return Forbid();
        }

        try
        {
            await _mediator.Send(new AssignBranchToUserCommand(id, tenantId, branchId), cancellationToken);
            return StatusCode(StatusCodes.Status201Created);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpDelete("{id:guid}/branches/{branchId:guid}")]
    public async Task<IActionResult> RemoveBranch(Guid id, Guid branchId, CancellationToken cancellationToken)
    {
        var callerTenantId = User.GetTenantId();
        try
        {
            var found = await _mediator.Send(new RemoveBranchFromUserCommand(id, branchId, callerTenantId), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (ForbiddenAccessException)
        {
            return Forbid();
        }
    }

    // --- Tenant assignment ---

    [RequirePermission("user", PermissionAction.Update)]
    [HttpGet("{id:guid}/tenants")]
    public async Task<IActionResult> GetUserTenants(Guid id, CancellationToken cancellationToken)
    {
        var callerTenantId = User.GetTenantId();
        var tenantIds = await _mediator.Send(new GetUserTenantsQuery(id, callerTenantId), cancellationToken);
        return Ok(tenantIds);
    }

    [RequirePermission("user", PermissionAction.Update)]
    [HttpPost("{id:guid}/tenants/{tenantId:guid}")]
    public async Task<IActionResult> AssignTenant(Guid id, Guid tenantId, [FromQuery] bool isDefault, CancellationToken cancellationToken)
    {
        var callerTenantId = User.GetTenantId();
        if (callerTenantId is not null && callerTenantId != tenantId)
        {
            return Forbid();
        }

        try
        {
            await _mediator.Send(new AssignTenantToUserCommand(id, tenantId, isDefault), cancellationToken);
            return StatusCode(StatusCodes.Status201Created);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [RequirePermission("user", PermissionAction.Update)]
    [HttpDelete("{id:guid}/tenants/{tenantId:guid}")]
    public async Task<IActionResult> RemoveTenant(Guid id, Guid tenantId, CancellationToken cancellationToken)
    {
        var callerTenantId = User.GetTenantId();
        if (callerTenantId is not null && callerTenantId != tenantId)
        {
            return Forbid();
        }

        var found = await _mediator.Send(new RemoveTenantFromUserCommand(id, tenantId), cancellationToken);
        return found ? NoContent() : NotFound();
    }
}
