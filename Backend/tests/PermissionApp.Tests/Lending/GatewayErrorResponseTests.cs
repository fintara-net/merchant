using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using PermissionApp.Application.Features.Lending.Gateway;
using PermissionApp.WebApi.Controllers;
using PermissionApp.WebApi.RateLimiting;

namespace PermissionApp.Tests.Lending;

/// <summary>What staff see when the gateway refuses or can't be reached: our words, never the gateway's.</summary>
public sealed class GatewayErrorResponseTests
{
    private static (ObjectResult Result, HttpContext Http) Handle(Exception exception)
    {
        var http = new DefaultHttpContext();
        var context = new ExceptionContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), []) { Exception = exception };
        new DashboardErrorsAttribute().OnException(context);
        Assert.True(context.ExceptionHandled);
        return (Assert.IsAssignableFrom<ObjectResult>(context.Result), http);
    }

    private static object? Prop(object value, string name) => value.GetType().GetProperty(name)?.GetValue(value);

    [Fact]
    public void A_rejection_about_a_field_is_shown_under_that_field()
    {
        var (result, _) = Handle(new PlusGatewayRejectedException(GatewayRejection.AccountNotFound));

        Assert.Equal(StatusCodes.Status409Conflict, result.StatusCode);
        var errors = Assert.IsType<Dictionary<string, string>>(Prop(result.Value!, "errors"));
        Assert.Equal(GatewayErrorMessages.For(GatewayRejection.AccountNotFound).Text, errors["accountNumber"]);
    }

    [Fact]
    public void A_rejection_without_a_field_is_a_message()
    {
        var (result, _) = Handle(new PlusGatewayRejectedException(GatewayRejection.CodeExpired));

        Assert.Equal(StatusCodes.Status409Conflict, result.StatusCode);
        Assert.Equal(GatewayErrorMessages.For(GatewayRejection.CodeExpired).Text, Prop(result.Value!, "message"));
        Assert.Null(Prop(result.Value!, "errors"));
    }

    [Fact]
    public void Slowing_down_is_a_429_with_retry_after()
    {
        var (result, http) = Handle(new PlusGatewayRejectedException(GatewayRejection.SlowDown, retryAfterSeconds: 42));

        Assert.Equal(StatusCodes.Status429TooManyRequests, result.StatusCode);
        Assert.Equal("42", http.Response.Headers.RetryAfter.ToString());
        Assert.Equal(42, Prop(result.Value!, "retryAfterSeconds"));
    }

    [Fact]
    public void Unavailable_is_a_502_with_our_text_never_the_internal_reason()
    {
        var (result, _) = Handle(new PlusGatewayUnavailableException("connect ECONNREFUSED 10.0.0.5:5080"));

        Assert.Equal(StatusCodes.Status502BadGateway, result.StatusCode);
        Assert.Equal(GatewayErrorMessages.Unavailable, Prop(result.Value!, "message"));
    }

    [Theory]
    [InlineData(nameof(LendingController.CreateApplication), RateLimitPolicies.LoanRequest)]
    [InlineData(nameof(LendingController.VerifyOtp), RateLimitPolicies.LoanConfirmation)]
    public void The_steps_that_text_or_check_a_code_are_rate_limited(string action, string policy)
    {
        var attribute = typeof(LendingController).GetMethod(action)!.GetCustomAttribute<EnableRateLimitingAttribute>();

        Assert.Equal(policy, attribute?.PolicyName);
    }
}
