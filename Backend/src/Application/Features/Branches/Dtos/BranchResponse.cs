namespace PermissionApp.Application.Features.Branches;

public sealed record BranchResponse(Guid Id, Guid TenantId, string Name, string Code, string Status, DateTime CreatedAt);
