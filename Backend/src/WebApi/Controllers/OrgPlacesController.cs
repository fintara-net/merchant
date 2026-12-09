using Microsoft.AspNetCore.Mvc;
using PermissionApp.Application.Features.Organisations.Places;

namespace PermissionApp.WebApi.Controllers;

/// <summary>
/// The branches and outlets the caller may see, for pickers and filters. No permission of its own:
/// it only lists names within the caller's scope (OrgScopeService), never anyone else's.
/// </summary>
[Route("api/v1/organisation/places")]
public sealed class OrgPlacesController(OrgPlacesService places) : DashboardControllerBase
{
    /// <param name="merchantId">Fintara only: whose places. Merchant users always get their own.</param>
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] Guid? merchantId, CancellationToken cancellationToken) =>
        Ok(await places.ForAsync(CallerId, merchantId, cancellationToken));
}
