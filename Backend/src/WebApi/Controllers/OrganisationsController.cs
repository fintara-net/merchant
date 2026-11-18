using Microsoft.AspNetCore.Mvc;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Organisations;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Authorization;

namespace PermissionApp.WebApi.Controllers;

[Route("api/v1/organisations")]
public sealed class OrganisationsController : DashboardControllerBase
{
    private readonly OrganisationService _organisations;

    public OrganisationsController(OrganisationService organisations)
    {
        _organisations = organisations;
    }

    /// <summary>Bank and merchant names for the transaction filters (ids and names only).</summary>
    [HttpGet("options")]
    [RequirePermission(DashboardResources.Transactions, PermissionAction.Read)]
    public async Task<IActionResult> Options(CancellationToken cancellationToken) =>
        Ok(await _organisations.ListOptionsAsync(CallerId, cancellationToken));
}
