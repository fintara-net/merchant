using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.WebApi.Extensions;

namespace PermissionApp.WebApi.Authentication;

/// <summary>
/// Marks a write endpoint that works without a recent 2FA check (signing in, the first password
/// change, setting up and verifying 2FA). Every use must also be listed in StepUpCoverageTests.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = false)]
public sealed class StepUpExemptAttribute : Attribute;

/// <summary>
/// Runs before every controller action (MvcSetup). A change (POST, PUT, PATCH, DELETE) needs a 2FA
/// check from the last few minutes; without one the answer is 403 with code TWO_FACTOR_REQUIRED,
/// which the dashboard turns into a code prompt and then sends the request again. Reads pass.
/// </summary>
public sealed class StepUpFilter(IStepUpCheck check) : IAsyncAuthorizationFilter, IOrderedFilter
{
    public const string Code = "TWO_FACTOR_REQUIRED";

    /// <summary>After the permission check (order 0): without the permission the answer is "forbidden", not a code prompt</summary>
    public int Order => 100;

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        var method = http.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method))
        {
            return;
        }
        if (context.ActionDescriptor.EndpointMetadata.OfType<StepUpExemptAttribute>().Any())
        {
            return;
        }
        // Not signed in: [Authorize] answers that (anonymous write endpoints are all exempt)
        if (http.User.GetUserId() is not { } userId)
        {
            return;
        }

        var outcome = await check.CheckAsync(userId, http.User.GetSessionId(), http.RequestAborted);
        if (outcome == StepUpOutcome.Allowed)
        {
            return;
        }

        var enrolled = outcome == StepUpOutcome.VerificationNeeded;
        context.Result = new ObjectResult(new
        {
            message = enrolled
                ? "Enter a code from your authenticator app to continue."
                : "Set up two-factor authentication to continue.",
            code = Code,
            enrolled
        })
        { StatusCode = StatusCodes.Status403Forbidden };
    }
}
