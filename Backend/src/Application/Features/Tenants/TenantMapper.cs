using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Tenants;

internal static class TenantMapper
{
    public static TenantResponse ToResponse(Tenant tenant) => new(
        tenant.Id,
        tenant.Name,
        tenant.Code,
        tenant.Description,
        tenant.Status.ToString(),
        tenant.CreatedAt);
}
