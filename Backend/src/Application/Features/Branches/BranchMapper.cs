using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Branches;

internal static class BranchMapper
{
    public static BranchResponse ToResponse(Branch branch) => new(
        branch.Id, branch.TenantId, branch.Name, branch.Code, branch.Status.ToString(), branch.CreatedAt);
}
