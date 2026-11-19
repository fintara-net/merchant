using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Roles;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Authorization;

namespace PermissionApp.WebApi.Controllers;

/// <summary>The dashboard's Roles page. The service also checks the caller is the super admin.</summary>
[Route("api/v1/roles")]
public sealed class RolesController : DashboardControllerBase
{
    private readonly RoleManagementService _roles;
    private readonly IValidator<SaveRoleRequest> _validator;

    public RolesController(RoleManagementService roles, IValidator<SaveRoleRequest> validator)
    {
        _roles = roles;
        _validator = validator;
    }

    [HttpGet]
    [RequirePermission(DashboardResources.Roles, PermissionAction.Read)]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(await _roles.ListAsync(CallerId, cancellationToken));

    /// <summary>Every permission a role can be given, grouped by area.</summary>
    [HttpGet("permission-catalogue")]
    [RequirePermission(DashboardResources.Roles, PermissionAction.Read)]
    public IActionResult Catalogue() => Ok(RoleManagementService.GetCatalogue());

    [HttpPost]
    [RequirePermission(DashboardResources.Roles, PermissionAction.Create)]
    public async Task<IActionResult> Create(SaveRoleRequest request, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(_validator, request, cancellationToken) is { } invalid) return invalid;
        var created = await _roles.CreateAsync(CallerId, request, cancellationToken);
        return Created($"/api/v1/roles/{created.Id}", created);
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(DashboardResources.Roles, PermissionAction.Update)]
    public async Task<IActionResult> Update(Guid id, SaveRoleRequest request, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(_validator, request, cancellationToken) is { } invalid) return invalid;
        return Ok(await _roles.UpdateAsync(CallerId, id, request, cancellationToken));
    }

    [HttpPost("{id:guid}/activate")]
    [RequirePermission(DashboardResources.Roles, PermissionAction.Update)]
    public async Task<IActionResult> Activate(Guid id, CancellationToken cancellationToken) =>
        Ok(await _roles.SetActiveAsync(CallerId, id, active: true, cancellationToken));

    [HttpPost("{id:guid}/deactivate")]
    [RequirePermission(DashboardResources.Roles, PermissionAction.Update)]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken cancellationToken) =>
        Ok(await _roles.SetActiveAsync(CallerId, id, active: false, cancellationToken));

    [HttpDelete("{id:guid}")]
    [RequirePermission(DashboardResources.Roles, PermissionAction.Delete)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await _roles.DeleteAsync(CallerId, id, cancellationToken);
        return NoContent();
    }
}
