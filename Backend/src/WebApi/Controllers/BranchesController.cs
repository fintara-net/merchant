using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PermissionApp.Application.Features.Branches;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Authorization;
using PermissionApp.WebApi.Extensions;

namespace PermissionApp.WebApi.Controllers;


[Authorize]
[ApiController]
[Route("api/v1/[controller]")]
public sealed class BranchesController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly IValidator<CreateBranchRequestDto> _createBranchRequestValidator;
    private readonly IValidator<UpdateBranchRequest> _updateBranchRequestValidator;

    public BranchesController(
        IMediator mediator,
        IValidator<CreateBranchRequestDto> createBranchRequestValidator,
        IValidator<UpdateBranchRequest> updateBranchRequestValidator)
    {
        _mediator = mediator;
        _createBranchRequestValidator = createBranchRequestValidator;
        _updateBranchRequestValidator = updateBranchRequestValidator;
    }

    [RequirePermission("branch", PermissionAction.Create)]
    [HttpPost]
    public async Task<IActionResult> CreateBranch(CreateBranchRequestDto request, CancellationToken cancellationToken)
    {
        var validationResult = await _createBranchRequestValidator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            foreach (var error in validationResult.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        // TenantId always comes from the caller's own claim, never the request body - a
        // branch can only ever be created inside the tenant the caller is scoped to.
        var callerTenantId = User.GetTenantId();
        if (callerTenantId is null)
        {
            return BadRequest(new { message = "A tenant-scoped session is required to create a branch." });
        }

        var command = new CreateBranchCommand(callerTenantId.Value, request.Name, request.Code);
        var id = await _mediator.Send(command, cancellationToken);

        return CreatedAtAction(nameof(GetBranchById), new { id }, null);
    }

    [RequirePermission("branch", PermissionAction.Read)]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetBranchById(Guid id, CancellationToken cancellationToken)
    {
        var branch = await _mediator.Send(new GetBranchByIdQuery(id), cancellationToken);
        return branch is null ? NotFound() : Ok(branch);
    }

    [RequirePermission("branch", PermissionAction.Read)]
    [HttpGet]
    public async Task<IActionResult> ListBranches([FromQuery] Guid tenantId, CancellationToken cancellationToken)
    {
        var callerTenantId = User.GetTenantId();

        if(callerTenantId is not null && callerTenantId != tenantId)
        {
            return Forbid();
        }

        if(callerTenantId is null && tenantId == Guid.Empty)
        {
            return BadRequest(new { message = "Super Admin must provide a valid tenantId." });
        }

        var branches = await _mediator.Send(new ListBranchesQuery(tenantId), cancellationToken);
        return Ok(branches);
    }

    [RequirePermission("branch", PermissionAction.Update)]
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> UpdateBranch(Guid id, UpdateBranchRequest request, CancellationToken cancellationToken)
    {
        var validationResult = await _updateBranchRequestValidator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            foreach (var error in validationResult.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var found = await _mediator.Send(new UpdateBranchCommand(id, request.Name, request.Code), cancellationToken);
        return found ? NoContent() : NotFound();
    }

    [RequirePermission("branch", PermissionAction.Delete)]
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteBranch(Guid id, CancellationToken cancellationToken)
    {
        var found = await _mediator.Send(new DeleteBranchCommand(id), cancellationToken);
        return found ? NoContent() : NotFound();
    }

    [RequirePermission("branch", PermissionAction.Update)]
    [HttpPost("{id:guid}/suspend")]
    public async Task<IActionResult> SuspendBranch(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var found = await _mediator.Send(new ChangeBranchStatusCommand(id, BranchStatus.Suspended), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    
    [RequirePermission("branch", PermissionAction.Update)]
    [HttpPost("{id:guid}/activate")]
    public async Task<IActionResult> ActivateBranch(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var found = await _mediator.Send(new ChangeBranchStatusCommand(id, BranchStatus.Active), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [RequirePermission("branch", PermissionAction.Update)]
    [HttpPost("{id:guid}/deactivate")]
    public async Task<IActionResult> DeactivateBranch(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var found = await _mediator.Send(new ChangeBranchStatusCommand(id, BranchStatus.Deactivated), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }
}
