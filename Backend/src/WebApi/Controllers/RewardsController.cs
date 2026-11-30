using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Rewards;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Authorization;
using PermissionApp.WebApi.RateLimiting;

namespace PermissionApp.WebApi.Controllers;

public sealed class RewardIssuanceFilters
{
    [FromQuery] public string? Status { get; init; }
    /// <summary>Super admin only; ignored for bank users, who always get their own bank.</summary>
    [FromQuery] public Guid? Bank { get; init; }
    [FromQuery] public string? Q { get; init; }
    [FromQuery] public int Page { get; init; } = 1;
    [FromQuery] public int PageSize { get; init; } = 25;
}

/// <summary>
/// Rewards: bank users issue their own bank's rewards through the redemption engine and see
/// their history. The bank always comes from the signed-in account, never from the request.
/// </summary>
[Route("api/v1/rewards")]
public sealed class RewardsController(RewardService rewards, IValidator<IssueRewardRequest> issueValidator) : DashboardControllerBase
{
    /// <summary>The rewards the caller's bank may issue, and whether issuing works right now.</summary>
    [HttpGet("catalog")]
    [RequirePermission(DashboardResources.Rewards, PermissionAction.Create)]
    public async Task<IActionResult> Catalog(CancellationToken cancellationToken) =>
        Ok(await rewards.CatalogAsync(CallerId, cancellationToken));

    /// <summary>
    /// Issues one reward. Send a new idempotencyKey per attempt; resending the same key returns
    /// the first result. A failed redemption is still 200 with status "failed".
    /// </summary>
    [HttpPost("issuances")]
    [EnableRateLimiting(RateLimitPolicies.RewardIssue)]
    [RequirePermission(DashboardResources.Rewards, PermissionAction.Create)]
    public async Task<IActionResult> Issue(IssueRewardRequest request, CancellationToken cancellationToken)
    {
        request = request with
        {
            ProductCode = (request.ProductCode ?? "").Trim(),
            MobileNumber = request.MobileNumber?.Trim(),
            CustomerReference = request.CustomerReference?.Trim()
        };
        if (await ValidateAsync(issueValidator, request, cancellationToken) is { } invalid) return invalid;
        return Ok(await rewards.IssueAsync(CallerId, request, HttpContext.TraceIdentifier, cancellationToken));
    }

    [HttpGet("issuances")]
    [RequirePermission(DashboardResources.Rewards, PermissionAction.Read)]
    public async Task<IActionResult> List([FromQuery] RewardIssuanceFilters filters, CancellationToken cancellationToken) =>
        Ok(await rewards.SearchAsync(CallerId,
            new RewardIssuanceQuery(filters.Status, filters.Bank, filters.Q, filters.Page, filters.PageSize), cancellationToken));

    [HttpGet("issuances/{id:guid}")]
    [RequirePermission(DashboardResources.Rewards, PermissionAction.Read)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        Ok(await rewards.GetAsync(CallerId, id, cancellationToken));
}

/// <summary>
/// Super admin: a bank's reward integration (engine client id, engine secret, on/off, and the
/// rewards it may issue). The secret is write-only: accepted on PUT, stored server-side, and
/// never returned; GET reports only whether one is saved.
/// </summary>
[Route("api/v1/issuing-banks/{bankId:guid}/reward-integration")]
public sealed class RewardIntegrationsController(
    RewardIntegrationService integrations, IValidator<SaveRewardIntegrationRequest> validator) : DashboardControllerBase
{
    [HttpGet]
    [RequirePermission(DashboardResources.IssuingBanks, PermissionAction.Read)]
    public async Task<IActionResult> Get(Guid bankId, CancellationToken cancellationToken) =>
        Ok(await integrations.GetAsync(CallerId, bankId, cancellationToken));

    [HttpPut]
    [RequirePermission(DashboardResources.IssuingBanks, PermissionAction.Update)]
    public async Task<IActionResult> Save(Guid bankId, SaveRewardIntegrationRequest request, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(validator, request, cancellationToken) is { } invalid) return invalid;
        return Ok(await integrations.SaveAsync(CallerId, bankId, request, cancellationToken));
    }
}
