using PermissionApp.Application.Features.Authorization;
using MediatR;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Branches;
using PermissionApp.Application.Features.Menus;
using PermissionApp.Application.Features.Permissions;
using PermissionApp.Application.Features.Roles;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Application.Features.Users;
using PermissionApp.Application.Logging;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Me;

public sealed class MeQueryHandler :
    IRequestHandler<GetMeQuery, MeResponse?>,
    IRequestHandler<GetMyPermissionsQuery, IReadOnlyDictionary<string, int>>,
    IRequestHandler<GetMyBranchesQuery, IReadOnlyList<MeBranchInfo>>,
    IRequestHandler<GetMyMenusQuery, IReadOnlyList<MenuItemResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly ITenantRepository _tenantRepository;
    private readonly IUserRoleRepository _userRoleRepository;
    private readonly IRoleRepository _roleRepository;
    private readonly IUserBranchRepository _userBranchRepository;
    private readonly IBranchRepository _branchRepository;
    private readonly IMenuRepository _menuRepository;
    private readonly IEffectivePermissionsResolver _effectivePermissionsResolver;
    private readonly ILoggerHelper _loggerHelper;

    public MeQueryHandler(
        IUserRepository userRepository,
        ITenantRepository tenantRepository,
        IUserRoleRepository userRoleRepository,
        IRoleRepository roleRepository,
        IUserBranchRepository userBranchRepository,
        IBranchRepository branchRepository,
        IMenuRepository menuRepository,
        IEffectivePermissionsResolver effectivePermissionsResolver,
        ILoggerHelper loggerHelper)
    {
        _userRepository = userRepository;
        _tenantRepository = tenantRepository;
        _userRoleRepository = userRoleRepository;
        _roleRepository = roleRepository;
        _userBranchRepository = userBranchRepository;
        _branchRepository = branchRepository;
        _menuRepository = menuRepository;
        _effectivePermissionsResolver = effectivePermissionsResolver;
        _loggerHelper = loggerHelper;
    }

    public async Task<MeResponse?> Handle(GetMeQuery request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId, cancellationToken);
        if (user is null)
        {
            return null;
        }

        // Bank and merchant users always belong to an organisation; refuse anything else
        // rather than guess, so nobody gets the wrong data scope.
        MeOrganisation? organisation = null;
        if (user.Type != UserType.SuperAdmin)
        {
            var tenant = user.OrganisationId is { } orgId
                ? await _tenantRepository.GetByIdAsync(orgId, cancellationToken)
                : null;
            if (tenant is null)
            {
                throw new ForbiddenAccessException("This account has no organisation.");
            }
            organisation = new MeOrganisation(tenant.Id, tenant.Name);
        }

        var permissions = await _effectivePermissionsResolver.ResolveAsync(user.Id, request.TenantId, cancellationToken);

        return new MeResponse(
            user.Id,
            string.Join(' ', new[] { user.FirstName, user.MiddleName, user.LastName }.Where(n => !string.IsNullOrWhiteSpace(n))),
            user.Email,
            user.Username,
            Role: user.Type switch
            {
                UserType.SuperAdmin => "Super Admin",
                UserType.Bank => "Bank",
                _ => "Merchant"
            },
            UserType: UserTypeNames.Of(user.Type),
            organisation,
            DashboardPermissions.FromGrants(permissions),
            user.MustChangePassword,
            user.TwoFactorEnabled);
    }

    public async Task<IReadOnlyDictionary<string, int>> Handle(GetMyPermissionsQuery request, CancellationToken cancellationToken)
    {
        var permissions = await ResolveCompactPermissionsAsync(request.UserId, request.TenantId, cancellationToken);
        _loggerHelper.LogDetail(request, "EffectivePermissionsResolved", new { request.UserId, request.TenantId, permissions });
        return permissions;
    }

    // Compact wire shape: {"branch": 7} instead of {"branch": ["Create","Read","Update"]} -
    // raw bitmask int per resource, resources with no access at all are omitted entirely.
    private async Task<IReadOnlyDictionary<string, int>> ResolveCompactPermissionsAsync(Guid userId, Guid? tenantId, CancellationToken cancellationToken)
    {
        var permissions = await _effectivePermissionsResolver.ResolveAsync(userId, tenantId, cancellationToken);
        return permissions
            .Where(kv => kv.Value != PermissionAction.None)
            .ToDictionary(kv => kv.Key, kv => (int)kv.Value);
    }

    private async Task<IReadOnlyList<Guid>> ResolveRoleIdsAsync(Guid userId, Guid? tenantId, CancellationToken cancellationToken)
    {
        return tenantId is not null
            ? await _userRoleRepository.GetRoleIdsAsync(userId, tenantId.Value, cancellationToken)
            : await _userRoleRepository.GetSystemRoleIdsAsync(userId, cancellationToken);
    }

    public async Task<IReadOnlyList<MeBranchInfo>> Handle(GetMyBranchesQuery request, CancellationToken cancellationToken)
    {
        return await ResolveBranchesAsync(request.UserId, request.TenantId, cancellationToken);
    }

    private async Task<IReadOnlyList<MeBranchInfo>> ResolveBranchesAsync(Guid userId, Guid? tenantId, CancellationToken cancellationToken)
    {
        var branchIds = await _userBranchRepository.GetBranchIdsAsync(userId, tenantId, cancellationToken);

        var branches = new List<MeBranchInfo>();
        foreach (var branchId in branchIds)
        {
            var branch = await _branchRepository.GetByIdAsync(branchId, cancellationToken);
            if (branch is not null)
            {
                branches.Add(new MeBranchInfo(branch.Id, branch.Name));
            }
        }

        return branches;
    }

    public async Task<IReadOnlyList<MenuItemResponse>> Handle(GetMyMenusQuery request, CancellationToken cancellationToken)
    {
        var permissions = await _effectivePermissionsResolver.ResolveAsync(request.UserId, request.TenantId, cancellationToken);

        var allMenus = await _menuRepository.GetAllActiveAsync(cancellationToken);
        var menusByParentId = allMenus
            .Where(m => m.ParentId is not null)
            .GroupBy(m => m.ParentId!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        return BuildMenuTree(null, allMenus, menusByParentId, permissions);
    }

    private static IReadOnlyList<MenuItemResponse> BuildMenuTree(
        Guid? parentId,
        IReadOnlyList<Menu> allMenus,
        Dictionary<Guid, List<Menu>> menusByParentId,
        IReadOnlyDictionary<string, PermissionAction> permissions)
    {
        var siblings = parentId is null
            ? allMenus.Where(m => m.ParentId is null)
            : menusByParentId.TryGetValue(parentId.Value, out var children) ? children : Enumerable.Empty<Menu>();

        var result = new List<MenuItemResponse>();
        foreach (var menu in siblings.OrderBy(m => m.SortOrder))
        {
            var childItems = BuildMenuTree(menu.Id, allMenus, menusByParentId, permissions);
            var hasChildren = menusByParentId.ContainsKey(menu.Id);

            var isVisible = menu.ResourceCode is null
                ? !hasChildren || childItems.Count > 0
                : permissions.TryGetValue(menu.ResourceCode, out var mask) && mask.Has(PermissionAction.Read);

            if (!isVisible)
            {
                continue;
            }

            result.Add(new MenuItemResponse(menu.Id, menu.Name, menu.Route, menu.Icon, menu.SortOrder, childItems));
        }

        return result;
    }
}
