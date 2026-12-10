using Microsoft.AspNetCore.Mvc;
using PermissionApp.WebApi.Authentication;

namespace PermissionApp.WebApi;

/// <summary>Options for every controller, in one place so the architecture tests can check them.</summary>
public static class MvcSetup
{
    public static void Configure(MvcOptions options)
    {
        // Changes need a recent 2FA check, unless the endpoint is [StepUpExempt]
        options.Filters.Add<StepUpFilter>();
    }
}
