using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Authorization;

namespace PermissionApp.WebApi.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public sealed class TenantsController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly IValidator<CreateTenantRequestDto> _createTenantRequestValidator;
    private readonly IValidator<UpdateTenantRequest> _updateTenantRequestValidator;

    public TenantsController(
        IMediator mediator,
        IValidator<CreateTenantRequestDto> createTenantRequestValidator,
        IValidator<UpdateTenantRequest> updateTenantRequestValidator)
    {
        _mediator = mediator;
        _createTenantRequestValidator = createTenantRequestValidator;
        _updateTenantRequestValidator = updateTenantRequestValidator;
    }

    [HttpPost]
    [RequirePermission("tenant", PermissionAction.Create)]
    public async Task<IActionResult> CreateTenant(CreateTenantRequestDto request, CancellationToken cancellationToken)
    {
        var validationResult = await _createTenantRequestValidator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            foreach (var error in validationResult.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var command = new CreateTenantCommand(request.Name, request.Code, request.Description);
        var id = await _mediator.Send(command, cancellationToken);

        return CreatedAtAction(nameof(GetTenantById), new { id }, null);
    }

    [HttpGet("{id:guid}")]
    [RequirePermission("tenant", PermissionAction.Read)]
    public async Task<IActionResult> GetTenantById(Guid id, CancellationToken cancellationToken)
    {
        var tenant = await _mediator.Send(new GetTenantByIdQuery(id), cancellationToken);
        return tenant is null ? NotFound() : Ok(tenant);
    }

    [HttpGet]
    [RequirePermission("tenant", PermissionAction.Read)]
    public async Task<IActionResult> ListTenants(CancellationToken cancellationToken)
    {
        var tenants = await _mediator.Send(new ListTenantsQuery(), cancellationToken);
        return Ok(tenants);
    }

    [HttpPut("{id:guid}")]
    [RequirePermission("tenant", PermissionAction.Update)]
    public async Task<IActionResult> UpdateTenant(Guid id, UpdateTenantRequest request, CancellationToken cancellationToken)
    {
        var validationResult = await _updateTenantRequestValidator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            foreach (var error in validationResult.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var found = await _mediator.Send(new UpdateTenantCommand(id, request.Name, request.Code, request.Description), cancellationToken);
        return found ? NoContent() : NotFound();
    }

    [HttpDelete("{id:guid}")]
    [RequirePermission("tenant", PermissionAction.Delete)]
    public async Task<IActionResult> DeleteTenant(Guid id, CancellationToken cancellationToken)
    {
        var found = await _mediator.Send(new DeleteTenantCommand(id), cancellationToken);
        return found ? NoContent() : NotFound();
    }

    [HttpPost("{id:guid}/suspend")]
    [RequirePermission("tenant", PermissionAction.Update)]
    public async Task<IActionResult> SuspendTenant(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var found = await _mediator.Send(new ChangeTenantStatusCommand(id, TenantStatus.Suspended), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpPost("{id:guid}/activate")]
    [RequirePermission("tenant", PermissionAction.Update)]
    public async Task<IActionResult> ActivateTenant(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var found = await _mediator.Send(new ChangeTenantStatusCommand(id, TenantStatus.Active), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpPost("{id:guid}/deactivate")]
    [RequirePermission("tenant", PermissionAction.Update)]
    public async Task<IActionResult> DeactivateTenant(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var found = await _mediator.Send(new ChangeTenantStatusCommand(id, TenantStatus.Deactivated), cancellationToken);
            return found ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }
}
