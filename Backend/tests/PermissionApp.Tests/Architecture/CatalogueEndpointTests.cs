using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Authorization;
using PermissionApp.WebApi.Controllers;

namespace PermissionApp.Tests.Architecture;

/// <summary>
/// Products, categories and brands are one catalogue shared by every merchant, and merchant roles
/// start with View only. So every endpoint must check its permission: reads need View, and
/// anything that changes the catalogue needs Add, Edit or Delete.
/// </summary>
public sealed class CatalogueEndpointTests
{
    public static TheoryData<Type, string> Controllers => new()
    {
        { typeof(ProductsController), DashboardResources.Products },
        { typeof(ProductCategoriesController), DashboardResources.ProductCategories },
        { typeof(BrandsController), DashboardResources.ProductBrands }
    };

    [Theory]
    [MemberData(nameof(Controllers))]
    public void Every_catalogue_endpoint_checks_its_permission(Type controller, string area)
    {
        var endpoints = controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any())
            .ToList();
        Assert.NotEmpty(endpoints);

        Assert.All(endpoints, endpoint =>
        {
            var check = endpoint.CustomAttributes.SingleOrDefault(a => a.AttributeType == typeof(RequirePermissionAttribute));
            Assert.True(check is not null, $"{controller.Name}.{endpoint.Name} has no [RequirePermission]");
            var (resource, action) = ((string)check!.ConstructorArguments[0].Value!, (PermissionAction)check.ConstructorArguments[1].Value!);

            var isRead = endpoint.GetCustomAttributes<HttpMethodAttribute>().All(h => h.HttpMethods.SequenceEqual(["GET"]));
            Assert.True(resource == area || (isRead && resource == DashboardResources.Products),
                $"{controller.Name}.{endpoint.Name} checks {resource}, not {area}");
            if (isRead)
            {
                Assert.Equal(PermissionAction.Read, action);
            }
            else
            {
                Assert.True(action is PermissionAction.Create or PermissionAction.Update or PermissionAction.Delete,
                    $"{controller.Name}.{endpoint.Name} changes the catalogue but only needs {action}");
            }
        });
    }
}
