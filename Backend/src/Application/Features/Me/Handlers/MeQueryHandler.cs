using PermissionApp.Application.Features.Authorization;
using MediatR;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Application.Features.Users.Credentials;
using PermissionApp.Application.Features.Branches;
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
    IRequestHandler<GetMyBranchesQuery, IReadOnlyList<MeBranchInfo>>
{
    private readonly IUserRepository _userRepository;
    private readonly ITenantRepository _tenantRepository;
    private readonly IUserRoleRepository _userRoleRepository;
    private readonly IRoleRepository _roleRepository;
    private readonly IUserBranchRepository _userBranchRepository;
    private readonly IBranchRepository _branchRepository;
    private readonly IEffectivePermissionsResolver _effectivePermissionsResolver;
    private readonly ILoggerHelper _loggerHelper;
    private readonly DemoAccounts _demoAccounts;
    private readonly TwoFactorPolicy _twoFactor;
    private readonly CredentialsEmailAvailability _credentialsEmail;

    public MeQueryHandler(
        IUserRepository userRepository,
        ITenantRepository tenantRepository,
        IUserRoleRepository userRoleRepository,
        IRoleRepository roleRepository,
        IUserBranchRepository userBranchRepository,
        IBranchRepository branchRepository,
        IEffectivePermissionsResolver effectivePermissionsResolver,
        ILoggerHelper loggerHelper,
        DemoAccounts demoAccounts,
        TwoFactorPolicy twoFactor,
        CredentialsEmailAvailability credentialsEmail)
    {
        _demoAccounts = demoAccounts;
        _twoFactor = twoFactor;
        _credentialsEmail = credentialsEmail;
        _userRepository = userRepository;
        _tenantRepository = tenantRepository;
        _userRoleRepository = userRoleRepository;
        _roleRepository = roleRepository;
        _userBranchRepository = userBranchRepository;
        _branchRepository = branchRepository;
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
            organisation = new MeOrganisation(tenant.Id, tenant.Name, tenant.Code, tenant.PhoneNumber,
                _demoAccounts.AddressFor(tenant.Code));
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
            user.TwoFactorEnabled,
            _twoFactor.Enabled,
            _demoAccounts.IsDemo(user),
            _credentialsEmail.IsAvailable);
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
}
