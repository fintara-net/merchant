using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Authorization;

namespace PermissionApp.WebApi.Controllers;

/// <summary>
/// The dashboard's Users page. Bank and merchant users can list their own organisation's
/// users. Each change needs its own permission, and merchant users can only change users of
/// their own merchant (checked by permission and again in the service).
/// </summary>
[Route("api/v1/users")]
public sealed class UsersController : DashboardControllerBase
{
    private readonly DashboardUserService _users;
    private readonly IValidator<CreateDashboardUserRequest> _createValidator;
    private readonly IValidator<UpdateDashboardUserRequest> _updateValidator;

    public UsersController(
        DashboardUserService users,
        IValidator<CreateDashboardUserRequest> createValidator,
        IValidator<UpdateDashboardUserRequest> updateValidator)
    {
        _users = users;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
    }

    [HttpGet]
    [RequirePermission(DashboardResources.Users, PermissionAction.Read)]
    public async Task<IActionResult> List(
        [FromQuery] string? type,
        [FromQuery] Guid? merchant,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] Guid? branch = null,
        [FromQuery] Guid? outlet = null,
        [FromQuery] bool withoutMerchants = false,
        CancellationToken cancellationToken = default) =>
        Ok(await _users.ListAsync(CallerId, type, merchant, page, pageSize, cancellationToken, branch, outlet, withoutMerchants));

    /// <summary>Each merchant whose users the caller reaches, with its user counts (User Management).</summary>
    [HttpGet("merchants")]
    [RequirePermission(DashboardResources.Users, PermissionAction.Read)]
    public async Task<IActionResult> MerchantGroups(CancellationToken cancellationToken) =>
        Ok(await _users.ListMerchantGroupsAsync(CallerId, cancellationToken));

    /// <summary>The active roles the caller can give to a merchant user.</summary>
    [HttpGet("merchant-roles")]
    [RequirePermission(DashboardResources.Users, PermissionAction.Read)]
    public async Task<IActionResult> MerchantRoles(CancellationToken cancellationToken) =>
        Ok(await _users.ListMerchantRolesAsync(CallerId, cancellationToken));

    /// <summary>Replaces a merchant user's role.</summary>
    [HttpPut("{id:guid}/role")]
    [RequirePermission(DashboardResources.Users, PermissionAction.Update)]
    public async Task<IActionResult> ChangeRole(Guid id, ChangeUserRoleRequest request, CancellationToken cancellationToken) =>
        Ok(await _users.ChangeRoleAsync(CallerId, id, request, cancellationToken));

    [HttpPost]
    [RequirePermission(DashboardResources.Users, PermissionAction.Create)]
    public async Task<IActionResult> Create(CreateDashboardUserRequest request, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(_createValidator, request, cancellationToken) is { } invalid) return invalid;
        var created = await _users.CreateAsync(CallerId, request, cancellationToken);
        return Created($"/api/v1/users/{created.User.Id}", created);
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(DashboardResources.Users, PermissionAction.Update)]
    public async Task<IActionResult> Update(Guid id, UpdateDashboardUserRequest request, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(_updateValidator, request, cancellationToken) is { } invalid) return invalid;
        return Ok(await _users.UpdateAsync(CallerId, id, request, cancellationToken));
    }

    [HttpPost("{id:guid}/lock")]
    [RequirePermission(DashboardResources.Users, PermissionAction.Lock)]
    public async Task<IActionResult> Lock(Guid id, CancellationToken cancellationToken) =>
        Ok(await _users.LockAsync(CallerId, id, cancellationToken));

    [HttpPost("{id:guid}/unlock")]
    [RequirePermission(DashboardResources.Users, PermissionAction.Lock)]
    public async Task<IActionResult> Unlock(Guid id, CancellationToken cancellationToken) =>
        Ok(await _users.UnlockAsync(CallerId, id, cancellationToken));

    [HttpPost("{id:guid}/activate")]
    [RequirePermission(DashboardResources.Users, PermissionAction.Delete)]
    public async Task<IActionResult> Activate(Guid id, CancellationToken cancellationToken) =>
        Ok(await _users.ActivateAsync(CallerId, id, cancellationToken));

    [HttpPost("{id:guid}/deactivate")]
    [RequirePermission(DashboardResources.Users, PermissionAction.Delete)]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken cancellationToken) =>
        Ok(await _users.DeactivateAsync(CallerId, id, cancellationToken));

    /// <summary>Sets a new temporary password (returned once) and signs the user out everywhere.</summary>
    [HttpPost("{id:guid}/reset-password")]
    [RequirePermission(DashboardResources.Users, PermissionAction.ResetPassword)]
    public async Task<IActionResult> ResetPassword(Guid id, CancellationToken cancellationToken) =>
        Ok(await _users.ResetPasswordAsync(CallerId, id, cancellationToken));

    /// <summary>
    /// Emails the user a fresh temporary password (their credentials email failed, or was lost).
    /// The password is never returned.
    /// </summary>
    [HttpPost("{id:guid}/resend-credentials")]
    [RequirePermission(DashboardResources.Users, PermissionAction.ResetPassword)]
    public async Task<IActionResult> ResendCredentials(Guid id, CancellationToken cancellationToken) =>
        Ok(await _users.ResendCredentialsAsync(CallerId, id, cancellationToken));

    /// <summary>Removes the user's authenticator (lost phone) and signs them out everywhere.</summary>
    [HttpPost("{id:guid}/reset-2fa")]
    [RequirePermission(DashboardResources.Users, PermissionAction.ResetTwoFactor)]
    public async Task<IActionResult> ResetTwoFactor(Guid id, CancellationToken cancellationToken) =>
        Ok(await _users.ResetTwoFactorAsync(CallerId, id, cancellationToken));
}
