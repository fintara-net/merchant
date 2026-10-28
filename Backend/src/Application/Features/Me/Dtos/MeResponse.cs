namespace PermissionApp.Application.Features.Me;

public sealed record MeResponse(
    MeUserInfo User,
    MeTenantInfo? Tenant,
    IReadOnlyList<MeBranchInfo> Branches,
    IReadOnlyList<string> Roles,
    IReadOnlyDictionary<string, int> Permissions
);

public sealed record MeUserInfo(
    Guid Id,
    string Username,
    string FullName
);

public sealed record MeTenantInfo(Guid Id, string Name);

public sealed record MeBranchInfo(Guid Id, string Name);