using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.WebApi.Authentication;

namespace PermissionApp.Tests.Authentication;

/// <summary>The server-side gate: writes without a recent 2FA check get a 403 the dashboard recognises.</summary>
public sealed class StepUpFilterTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid SessionId = Guid.NewGuid();

    private sealed class StubCheck(StepUpOutcome outcome) : IStepUpCheck
    {
        public int Calls { get; private set; }
        public (Guid UserId, Guid? SessionId) Last { get; private set; }

        public Task<StepUpOutcome> CheckAsync(Guid userId, Guid? sessionId, CancellationToken cancellationToken)
        {
            Calls++;
            Last = (userId, sessionId);
            return Task.FromResult(outcome);
        }
    }

    private static AuthorizationFilterContext Context(string method, bool signedIn = true, bool exempt = false)
    {
        var http = new DefaultHttpContext();
        http.Request.Method = method;
        if (signedIn)
        {
            http.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim("userid", UserId.ToString()), new Claim("session_id", SessionId.ToString())], "Bearer"));
        }
        var action = new ActionDescriptor { EndpointMetadata = exempt ? [new StepUpExemptAttribute()] : [] };
        return new AuthorizationFilterContext(new ActionContext(http, new RouteData(), action), []);
    }

    private static async Task<(AuthorizationFilterContext Context, StubCheck Check)> RunAsync(
        StepUpOutcome outcome, string method, bool signedIn = true, bool exempt = false)
    {
        var check = new StubCheck(outcome);
        var context = Context(method, signedIn, exempt);
        await new StepUpFilter(check).OnAuthorizationAsync(context);
        return (context, check);
    }

    private static JsonElement Body(IActionResult? result)
    {
        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, objectResult.StatusCode);
        return JsonSerializer.SerializeToElement(objectResult.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task A_write_without_2fa_set_up_is_refused_with_the_code_and_not_enrolled(string method)
    {
        var (context, check) = await RunAsync(StepUpOutcome.NotEnrolled, method);

        var body = Body(context.Result);
        Assert.Equal(StepUpFilter.Code, body.GetProperty("code").GetString());
        Assert.Equal("TWO_FACTOR_REQUIRED", StepUpFilter.Code);
        Assert.False(body.GetProperty("enrolled").GetBoolean());
        Assert.Equal((UserId, SessionId), check.Last);
    }

    [Fact]
    public async Task A_write_after_the_window_is_refused_as_enrolled()
    {
        var (context, _) = await RunAsync(StepUpOutcome.VerificationNeeded, "POST");

        Assert.True(Body(context.Result).GetProperty("enrolled").GetBoolean());
    }

    [Fact]
    public async Task A_write_with_a_recent_check_goes_through()
    {
        var (context, _) = await RunAsync(StepUpOutcome.Allowed, "POST");

        Assert.Null(context.Result);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("HEAD")]
    [InlineData("OPTIONS")]
    public async Task Reads_never_need_it(string method)
    {
        var (context, check) = await RunAsync(StepUpOutcome.NotEnrolled, method);

        Assert.Null(context.Result);
        Assert.Equal(0, check.Calls);
    }

    [Fact]
    public async Task An_exempt_endpoint_is_left_alone()
    {
        var (context, check) = await RunAsync(StepUpOutcome.NotEnrolled, "POST", exempt: true);

        Assert.Null(context.Result);
        Assert.Equal(0, check.Calls);
    }

    [Fact]
    public async Task Without_a_signed_in_user_it_leaves_the_answer_to_sign_in_checks()
    {
        var (context, check) = await RunAsync(StepUpOutcome.NotEnrolled, "POST", signedIn: false);

        Assert.Null(context.Result);
        Assert.Equal(0, check.Calls);
    }

    [Fact]
    public void It_runs_after_the_permission_check()
    {
        // A user without the permission gets "forbidden", not a pointless 2FA prompt
        Assert.True(new StepUpFilter(new StubCheck(StepUpOutcome.Allowed)).Order > 0);
    }
}
