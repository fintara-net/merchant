using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Organisations;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Authorization;

namespace PermissionApp.WebApi.Controllers;

[Route("api/v1/issuing-banks")]
public sealed class IssuingBanksController : DashboardControllerBase
{
    private readonly OrganisationService _organisations;
    private readonly IValidator<IssuingBankRequest> _validator;

    public IssuingBanksController(OrganisationService organisations, IValidator<IssuingBankRequest> validator)
    {
        _organisations = organisations;
        _validator = validator;
    }

    [HttpGet]
    [RequirePermission(DashboardResources.IssuingBanks, PermissionAction.Read)]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(await _organisations.ListBanksAsync(cancellationToken));

    [HttpPost]
    [RequirePermission(DashboardResources.IssuingBanks, PermissionAction.Create)]
    public async Task<IActionResult> Create(IssuingBankRequest request, CancellationToken cancellationToken)
    {
        request = Normalise(request);
        if (await ValidateAsync(_validator, request, cancellationToken) is { } invalid) return invalid;
        var bank = await _organisations.CreateBankAsync(CallerId, request, cancellationToken);
        return Created($"/api/v1/issuing-banks/{bank.Id}", bank);
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(DashboardResources.IssuingBanks, PermissionAction.Update)]
    public async Task<IActionResult> Update(Guid id, IssuingBankRequest request, CancellationToken cancellationToken)
    {
        request = Normalise(request);
        if (await ValidateAsync(_validator, request, cancellationToken) is { } invalid) return invalid;
        return Ok(await _organisations.UpdateBankAsync(CallerId, id, request, cancellationToken));
    }

    private static IssuingBankRequest Normalise(IssuingBankRequest r) =>
        r with { SwiftCode = (r.SwiftCode ?? "").Trim().ToUpperInvariant() };
}
