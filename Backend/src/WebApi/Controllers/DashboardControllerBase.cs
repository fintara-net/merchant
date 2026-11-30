using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Lending;
using PermissionApp.Application.Features.Rewards;
using PermissionApp.WebApi.Extensions;

namespace PermissionApp.WebApi.Controllers;

/// <summary>
/// Shared plumbing for the dashboard endpoints. Errors come back as
/// <c>{ message, errors: { field: message } }</c>, with field names as the dashboard's forms
/// spell them (camelCase, nested with dots), so the UI can show each error under its input.
/// </summary>
[Authorize]
[ApiController]
[DashboardErrors]
public abstract class DashboardControllerBase : ControllerBase
{
    /// <summary>The signed-in user's id. [Authorize] guarantees there is one.</summary>
    protected Guid CallerId => User.GetUserId() ?? throw new ForbiddenAccessException("Not signed in.");

    /// <summary>Validates the body; returns a 400 result to send back, or null when it is valid.</summary>
    protected async Task<IActionResult?> ValidateAsync<T>(IValidator<T> validator, T request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new { message = "Request body is required." });
        }

        var result = await validator.ValidateAsync(request, cancellationToken);
        if (result.IsValid)
        {
            return null;
        }

        var errors = result.Errors
            .GroupBy(e => FieldName(e.PropertyName))
            .ToDictionary(g => g.Key, g => g.First().ErrorMessage);
        return BadRequest(new { message = "Some fields are not valid.", errors });
    }

    /// <summary>"Login.Username" → "login.username"; "Shareholders[0].Name" → "shareholders.0.name" (the form's path)</summary>
    private static string FieldName(string propertyName) =>
        string.Join('.', System.Text.RegularExpressions.Regex.Replace(propertyName, @"\[(\d+)\]", ".$1").Split('.').Select(part =>
            part.Length == 0 ? part : char.ToLowerInvariant(part[0]) + part[1..]));
}

/// <summary>Maps application exceptions to HTTP responses for the dashboard controllers.</summary>
public sealed class DashboardErrorsAttribute : ExceptionFilterAttribute
{
    public override void OnException(ExceptionContext context)
    {
        IActionResult? result = context.Exception switch
        {
            ConflictException e => new ConflictObjectResult(new { message = e.Message, errors = e.FieldErrors }),
            FieldErrorsException e => new BadRequestObjectResult(new { message = e.Message, errors = e.FieldErrors }),
            NotFoundException e => new NotFoundObjectResult(new { message = e.Message }),
            ForbiddenAccessException e => new ObjectResult(new { message = e.Message }) { StatusCode = StatusCodes.Status403Forbidden },
            LosRejectedException e => new ObjectResult(new { message = e.Message, retryAfterSeconds = e.RetryAfterSeconds }) { StatusCode = e.StatusCode },
            LosUnavailableException e => new ObjectResult(new { message = e.Message }) { StatusCode = StatusCodes.Status502BadGateway },
            // Not set up, turned off, or the secret is missing: nothing was sent to the engine
            // The secret couldn't be saved; nothing changed. The message never holds the secret.
            RewardSecretStorageUnavailableException e => new ObjectResult(new { message = e.Message, code = "secret_storage_unavailable" }) { StatusCode = StatusCodes.Status503ServiceUnavailable },
            RewardsUnavailableException e => new ObjectResult(new { message = e.Message, code = "rewards_unavailable" }) { StatusCode = StatusCodes.Status503ServiceUnavailable },
            _ => null
        };

        if (result is not null)
        {
            context.Result = result;
            context.ExceptionHandled = true;
        }
    }
}
