using Microsoft.AspNetCore.Mvc.Filters;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Extensions;

namespace PermissionApp.WebApi.Authorization;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public class RequirePermissionAttribute : Attribute, IAsyncAuthorizationFilter
{
    private readonly string _resource;
    private readonly PermissionAction _action;

    public RequirePermissionAttribute(string resource, PermissionAction action)
    {
        _resource = resource;
        _action = action;
    }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var user = context.HttpContext.User;

        var userId = user.GetUserId();
        if (userId is null)
        {
            context.Result = new Microsoft.AspNetCore.Mvc.UnauthorizedResult();
            return;
        }

        var tenantId = user.GetTenantId();

        var permissionService = context.HttpContext.RequestServices.GetRequiredService<IPermissionService>();

        var hasPermission = await permissionService.HasPermissionAsync(userId.Value, tenantId, _resource, _action, context.HttpContext.RequestAborted);

        if (!hasPermission)
        {
            context.Result = new Microsoft.AspNetCore.Mvc.ForbidResult();
        }
    }
}