using PermissionApp.Application.Features.Organisations.Places;
using Microsoft.AspNetCore.Identity;
using PermissionApp.Application.Common;
using PermissionApp.Application.Common.Outbox;
using PermissionApp.Application.Features.Users.Credentials;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Organisations;
using PermissionApp.Application.Features.Permissions;
using PermissionApp.Application.Features.Roles;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Users;

/// <summary>
/// Users page rules:
/// - Bank and merchant users only ever see their own organisation's users.
/// - The super admin can change any user. A merchant user whose role allows a change can make
///   it only for users of their own merchant who have no more access than they do, and never
///   to their own access (enforced by permissions on the endpoints, and again here).
/// - No new super admins; the seeded one can't be locked or deactivated.
/// - A user's type and organisation never change after creation.
/// </summary>
public sealed class DashboardUserService
{
    private const int MaxPageSize = 100;

    private readonly IUserRepository _users;
    private readonly ITenantRepository _tenants;
    private readonly IUserTenantRepository _userTenants;
    private readonly IUserRoleRepository _userRoles;
    private readonly IRoleRepository _roles;
    private readonly IRefreshTokenRepository _refreshTokens;
    private readonly IRecoveryCodeRepository _recoveryCodes;
    private readonly ISuperAdminGuard _superAdminGuard;
    private readonly IEffectivePermissionsResolver _effectivePermissions;
    private readonly IRolePermissionRepository _rolePermissions;
    private readonly IPermissionRepository _permissions;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly ITransactionRunner _transaction;
    private readonly IAuditLog _audit;
    private readonly TimeProvider _time;
    private readonly MerchantScope _scope;
    private readonly OrgScopeService _places;
    private readonly IOutbox _outbox;
    private readonly CredentialsEmailAvailability _credentialsEmail;

    public DashboardUserService(
        IUserRepository users,
        ITenantRepository tenants,
        IUserTenantRepository userTenants,
        IUserRoleRepository userRoles,
        IRoleRepository roles,
        IRefreshTokenRepository refreshTokens,
        IRecoveryCodeRepository recoveryCodes,
        ISuperAdminGuard superAdminGuard,
        IEffectivePermissionsResolver effectivePermissions,
        IRolePermissionRepository rolePermissions,
        IPermissionRepository permissions,
        IPasswordHasher<User> passwordHasher,
        ITransactionRunner transaction,
        IAuditLog audit,
        TimeProvider time,
        MerchantScope scope,
        OrgScopeService places,
        IOutbox outbox,
        CredentialsEmailAvailability credentialsEmail)
    {
        _places = places;
        _outbox = outbox;
        _credentialsEmail = credentialsEmail;
        _users = users;
        _tenants = tenants;
        _userTenants = userTenants;
        _userRoles = userRoles;
        _roles = roles;
        _refreshTokens = refreshTokens;
        _recoveryCodes = recoveryCodes;
        _superAdminGuard = superAdminGuard;
        _effectivePermissions = effectivePermissions;
        _rolePermissions = rolePermissions;
        _permissions = permissions;
        _passwordHasher = passwordHasher;
        _transaction = transaction;
        _audit = audit;
        _time = time;
        _scope = scope;
    }

    /// <param name="branchId">Only users at this branch (its manager) and its outlets, within the caller's scope.</param>
    /// <param name="outletId">Only users at this outlet, within the caller's scope.</param>
    /// <param name="withoutMerchants">Leave merchant users out: User Management lists them per merchant.</param>
    public async Task<DashboardUserPage> ListAsync(
        Guid callerId, string? type, Guid? merchantId, int page, int pageSize, CancellationToken cancellationToken,
        Guid? branchId = null, Guid? outletId = null, bool withoutMerchants = false)
    {
        var caller = await GetCallerAsync(callerId, cancellationToken);
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var (organisationIds, placeIds) = await ReachAsync(caller, merchantId, branchId, outletId, cancellationToken);
        var result = await _users.SearchAsync(
            new UserSearch(UserTypeNames.Parse(type), organisationIds, page, pageSize, placeIds, withoutMerchants), cancellationToken);
        var protectedId = await GetProtectedSuperAdminIdAsync(result.Items, cancellationToken);
        var ids = result.Items.Select(u => u.Id).ToList();
        var roles = await _userRoles.GetAssignedRolesAsync(ids, cancellationToken);
        var places = await PlacesOfAsync(ids, cancellationToken);
        var items = result.Items.Select(u => ToResponse(u, u.Id == protectedId, roles.GetValueOrDefault(u.Id), places.GetValueOrDefault(u.Id))).ToList();
        return new DashboardUserPage(items, page, pageSize, result.Total, result.ActiveCount);
    }

    /// <summary>
    /// Each merchant whose users the caller reaches, with how many users it has and how many can
    /// sign in, by name. Merchants still being onboarded are left out unless they have users.
    /// Bank users reach no merchant.
    /// </summary>
    public async Task<IReadOnlyList<MerchantUserGroup>> ListMerchantGroupsAsync(Guid callerId, CancellationToken cancellationToken)
    {
        var caller = await GetCallerAsync(callerId, cancellationToken);
        if (caller.Type == UserType.Bank) return [];

        var (organisationIds, placeIds) = await ReachAsync(caller, null, null, null, cancellationToken);
        var counts = await _users.CountMerchantUsersAsync(organisationIds, placeIds, cancellationToken);
        return (await _tenants.GetByTypeAsync(TenantType.Merchant, cancellationToken))
            .Where(m => organisationIds is null || organisationIds.Contains(m.Id))
            .Where(m => m.OnboardingStatus is null or MerchantOnboardingStatus.Active || counts.ContainsKey(m.Id))
            .OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .Select(m =>
            {
                var c = counts.GetValueOrDefault(m.Id) ?? new UserCounts(0, 0);
                return new MerchantUserGroup(m.Id, m.Name, m.Code, m.Status == TenantStatus.Active ? "active" : "inactive", c.Users, c.Active);
            })
            .ToList();
    }

    /// <summary>
    /// Whose users the caller reaches: organisations (null for all) and, for a branch or outlet
    /// manager or a branch/outlet filter, places.
    /// </summary>
    private async Task<(IReadOnlyCollection<Guid>? OrganisationIds, IReadOnlyCollection<Guid>? PlaceIds)> ReachAsync(
        User caller, Guid? merchantId, Guid? branchId, Guid? outletId, CancellationToken cancellationToken)
    {
        // Bank users are pinned to their own bank; merchant users to their own merchant and the
        // merchants it onboarded, whatever they ask for
        IReadOnlyCollection<Guid>? organisationIds;
        if (caller.Type == UserType.SuperAdmin)
        {
            organisationIds = merchantId is { } requested ? [requested] : null;
        }
        else if (caller.Type == UserType.Merchant)
        {
            var scope = await _scope.UserMerchantIdsAsync(caller, cancellationToken) ?? new HashSet<Guid>();
            organisationIds = merchantId is { } requested ? (scope.Contains(requested) ? [requested] : []) : scope.ToList();
        }
        else
        {
            organisationIds = caller.OrganisationId is { } own ? [own] : [];
        }

        // Branch and outlet managers see only the users placed within what they see
        IReadOnlyCollection<Guid>? placeIds = null;
        var org = caller.Type == UserType.Bank ? OrgScope.Nothing : await _places.OfAsync(caller, cancellationToken);
        if (caller.Type == UserType.Merchant && org.IsNarrowed && org.MerchantId is { } placedAt)
        {
            placeIds = [.. OrgScopeService.UserPlacesOf(org)];
            organisationIds = [placedAt];
        }
        // A branch or outlet filter, kept within the caller's scope
        if (await _places.UserPlacesForFilterAsync(org, branchId, outletId, cancellationToken) is { } filtered)
        {
            placeIds = placeIds is null ? [.. filtered] : [.. placeIds.Intersect(filtered)];
        }
        return (organisationIds, placeIds);
    }

    /// <summary>The active merchant roles the caller may give: built-in roles first, then by name.</summary>
    public async Task<IReadOnlyList<DashboardRoleOption>> ListMerchantRolesAsync(Guid callerId, CancellationToken cancellationToken)
    {
        var caller = await GetCallerAsync(callerId, cancellationToken);
        var roles = (await _roles.GetByTenantIdAsync(tenantId: null, cancellationToken))
            .Where(r => r.IsActive && DashboardRoles.IsForMerchants(r.Code))
            .OrderBy(r => DashboardRoles.IsBuiltIn(r.Code) ? 0 : 1)
            .ThenBy(r => r.Name);

        var options = new List<DashboardRoleOption>();
        foreach (var role in roles)
        {
            if (await IsWithinCallerAsync(caller, role, cancellationToken))
            {
                options.Add(new DashboardRoleOption(role.Code, role.Name, role.Description ?? ""));
            }
        }
        return options;
    }

    /// <summary>
    /// Gives a merchant user a different role. A user holds one role, so this replaces what
    /// they had. It applies at once, because permissions are read on every request.
    /// </summary>
    public async Task<DashboardUserResponse> ChangeRoleAsync(Guid callerId, Guid id, ChangeUserRoleRequest request, CancellationToken cancellationToken)
    {
        var (caller, user) = await GetManagedUserAsync(callerId, id, PermissionAction.Update, cancellationToken);
        RefuseOwnAccount(caller, user, "You can't change your own role.");
        if (user.Type != UserType.Merchant || user.OrganisationId is not { } merchantId)
        {
            throw new ForbiddenAccessException("Only merchant users can be given a role here.");
        }

        // Only what they may do changes; where they work stays (that's edited with their details)
        var role = await GetMerchantRoleAsync(caller, request.RoleCode, cancellationToken);

        var current = await _userRoles.GetByUserAsync(user.Id, merchantId, cancellationToken);
        if (current.Count == 1 && current[0].RoleId == role.Id)
        {
            return await RespondAsync(user, isProtected: false, cancellationToken);
        }

        var previous = await _userRoles.GetAssignedRolesAsync([user.Id], cancellationToken);
        await _transaction.RunAsync(async () =>
        {
            foreach (var assignment in current)
            {
                await _userRoles.RemoveAsync(assignment, cancellationToken);
            }
            await _userRoles.AddAsync(new UserRole(user.Id, merchantId, role.Id), cancellationToken);

            await _audit.WriteAsync(callerId, "user.role_changed", "User", user.Id,
                new { user.Username, From = previous.GetValueOrDefault(user.Id)?.Code, To = role.Code }, cancellationToken);
            return user;
        }, cancellationToken);

        return await RespondAsync(user, isProtected: false, cancellationToken);
    }

    public async Task<CreatedDashboardUserResponse> CreateAsync(Guid callerId, CreateDashboardUserRequest request, CancellationToken cancellationToken)
    {
        var caller = await RequireUserPermissionAsync(callerId, PermissionAction.Create, cancellationToken);

        // The validator allows these two types as well; this is the backstop
        var type = UserTypeNames.Parse(request.UserType);
        var (organisation, role) = type switch
        {
            UserType.Bank when caller.Type == UserType.SuperAdmin => await GetBankPlacementAsync(request, cancellationToken),
            UserType.Merchant => await GetMerchantPlacementAsync(caller, request, cancellationToken),
            _ => throw new ForbiddenAccessException("You can't create this type of user.")
        };

        var placeId = type == UserType.Merchant
            ? await PlaceForAsync(caller, organisation.Id, request.BranchId, request.OutletId, cancellationToken)
            : null;

        var email = request.Email.Trim().ToLowerInvariant();
        var username = request.Username.Trim();
        await CheckUniqueAsync(username, email, exceptId: null, cancellationToken);

        if (request.EmailCredentials && !_credentialsEmail.IsAvailable)
        {
            throw new FieldErrorsException("emailCredentials", EmailNotSetUpMessage);
        }

        // Emailed: the worker makes the password when it sends, so it's never returned or stored.
        // Until then the account has a random password nobody knows.
        var temporaryPassword = request.EmailCredentials ? null : TemporaryPassword.Generate();

        var user = await _transaction.RunAsync(async () =>
        {
            var user = new User(username, email, "pending", request.FirstName.Trim(), request.LastName.Trim(),
                request.PhoneNumber, type!.Value, organisation.Id, request.MiddleName?.Trim());
            user.SetTemporaryPassword(_passwordHasher.HashPassword(user, temporaryPassword ?? TemporaryPassword.Generate()));
            if (request.EmailCredentials)
            {
                user.AwaitCredentialEmail();
            }
            user.SetActive(request.Status == StatusValues.Active);
            await _users.AddAsync(user, cancellationToken);
            await _userTenants.AddAsync(new UserTenant(user.Id, organisation.Id, isDefault: true, isActive: true), cancellationToken);
            await _userRoles.AddAsync(new UserRole(user.Id, organisation.Id, role.Id), cancellationToken);
            if (placeId is not null) await _places.SetPlaceAsync(user.Id, organisation.Id, placeId, cancellationToken);
            if (request.EmailCredentials)
            {
                await _outbox.EnqueueAsync(CredentialsEmailHandler.Kind, user.Id, cancellationToken);
            }

            await _audit.WriteAsync(callerId, "user.created", "User", user.Id,
                new { user.Username, user.Email, Type = UserTypeNames.Of(user.Type), OrganisationId = organisation.Id, Role = role.Code, PlaceId = placeId, request.Status, request.EmailCredentials }, cancellationToken);
            return user;
        }, cancellationToken);

        return new CreatedDashboardUserResponse(await RespondAsync(user, isProtected: false, cancellationToken), temporaryPassword);
    }

    public async Task<DashboardUserResponse> UpdateAsync(Guid callerId, Guid id, UpdateDashboardUserRequest request, CancellationToken cancellationToken)
    {
        var (caller, user) = await GetManagedUserAsync(callerId, id, PermissionAction.Update, cancellationToken);
        var isProtected = await _superAdminGuard.IsProtectedSuperAdminAsync(user.Id, cancellationToken);
        var active = request.Status == StatusValues.Active;
        if (isProtected && !active)
        {
            throw new ForbiddenAccessException("The main super admin can't be deactivated.");
        }
        if (!active)
        {
            RefuseOwnAccount(caller, user, "You can't deactivate your own account.");
        }
        // Editing can't be used to get around the separate activate and deactivate permission
        if (active != (user.Status == UserStatus.Active))
        {
            await RequireUserPermissionAsync(callerId, PermissionAction.Delete, cancellationToken);
        }

        var email = request.Email.Trim().ToLowerInvariant();
        var username = request.Username.Trim();
        await CheckUniqueAsync(username, email, exceptId: user.Id, cancellationToken);

        // Where a merchant user works ("Works at"), checked like on creation. Nobody moves
        // themselves: that would widen what they see.
        (Guid Merchant, Guid? Place)? move = null;
        if (user.Type == UserType.Merchant && user.OrganisationId is { } merchantId)
        {
            var wanted = await PlaceForAsync(caller, merchantId, request.BranchId, request.OutletId, cancellationToken);
            var now = (await _places.PlacementsOfUsersAsync([user.Id], cancellationToken)).TryGetValue(user.Id, out var at) ? at : (Guid?)null;
            if (wanted != now)
            {
                RefuseOwnAccount(caller, user, "You can't change where you work.");
                move = (merchantId, wanted);
            }
        }

        var wasActive = user.Status == UserStatus.Active;
        user.UpdateDetails(username, email, request.FirstName.Trim(), request.MiddleName?.Trim(), request.LastName.Trim(), request.PhoneNumber);
        user.SetActive(active);
        await _users.UpdateAsync(user, cancellationToken);
        if (move is { } m) await _places.SetPlaceAsync(user.Id, m.Merchant, m.Place, cancellationToken);
        if (wasActive && !active)
        {
            await _refreshTokens.RevokeAllActiveForUserAsync(user.Id, cancellationToken);
        }

        await _audit.WriteAsync(callerId, "user.updated", "User", user.Id,
            new { user.Username, user.Email, user.FirstName, user.MiddleName, user.LastName, user.PhoneNumber, request.Status }, cancellationToken);
        return await RespondAsync(user, isProtected, cancellationToken);
    }

    public Task<DashboardUserResponse> LockAsync(Guid callerId, Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(callerId, id, PermissionAction.Lock, "user.locked", "locked", user => user.LockIndefinitely(), signOut: true, cancellationToken);

    public Task<DashboardUserResponse> UnlockAsync(Guid callerId, Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(callerId, id, PermissionAction.Lock, "user.unlocked", "unlocked", user =>
        {
            var now = _time.GetUtcNow().UtcDateTime;
            if (user.IsLockedAt(now)) user.Unlock(now);
        }, signOut: false, cancellationToken);

    public Task<DashboardUserResponse> ActivateAsync(Guid callerId, Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(callerId, id, PermissionAction.Delete, "user.activated", "activated", user => user.SetActive(true), signOut: false, cancellationToken);

    public Task<DashboardUserResponse> DeactivateAsync(Guid callerId, Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(callerId, id, PermissionAction.Delete, "user.deactivated", "deactivated", user => user.SetActive(false), signOut: true, cancellationToken);

    /// <summary>
    /// Replaces the user's password with a new temporary one and signs them out everywhere.
    /// The password is returned once for the admin to pass on; only its hash is stored.
    /// A lockout from wrong passwords is cleared, but an admin lock stays.
    /// </summary>
    public async Task<CreatedDashboardUserResponse> ResetPasswordAsync(Guid callerId, Guid id, CancellationToken cancellationToken)
    {
        var (caller, user) = await GetManagedUserAsync(callerId, id, PermissionAction.ResetPassword, cancellationToken);
        RefuseOwnAccount(caller, user, "You can't reset your own password here.");
        // The main super admin's password is managed through configuration, not this page
        if (await _superAdminGuard.IsProtectedSuperAdminAsync(user.Id, cancellationToken))
        {
            throw new ForbiddenAccessException("The main super admin's password can't be reset here.");
        }

        var temporaryPassword = TemporaryPassword.Generate();
        await _transaction.RunAsync(async () =>
        {
            user.SetTemporaryPassword(_passwordHasher.HashPassword(user, temporaryPassword));
            var now = _time.GetUtcNow().UtcDateTime;
            if (!user.IsLockedByAdmin && user.IsLockedAt(now))
            {
                user.Unlock(now);
            }
            await _users.UpdateAsync(user, cancellationToken);
            await _refreshTokens.RevokeAllActiveForUserAsync(user.Id, cancellationToken);
            await _audit.WriteAsync(callerId, "user.password_reset", "User", user.Id, new { user.Username }, cancellationToken);
            return user;
        }, cancellationToken);

        return new CreatedDashboardUserResponse(await RespondAsync(user, isProtected: false, cancellationToken), temporaryPassword);
    }

    /// <summary>
    /// For a lost phone: removes the user's authenticator and recovery codes and signs them
    /// out everywhere. They set up a new authenticator at their next sign-in.
    /// </summary>
    public const string EmailNotSetUpMessage = "Email isn't set up on this server, so the password can't be emailed.";

    /// <summary>
    /// Emails the user a fresh temporary password (made when the email is sent; the old one stops
    /// working then). For a user whose credentials email failed, or who lost it.
    /// </summary>
    public async Task<DashboardUserResponse> ResendCredentialsAsync(Guid callerId, Guid id, CancellationToken cancellationToken)
    {
        var (caller, user) = await GetManagedUserAsync(callerId, id, PermissionAction.ResetPassword, cancellationToken);
        RefuseOwnAccount(caller, user, "You can't resend your own sign-in details.");
        if (await _superAdminGuard.IsProtectedSuperAdminAsync(user.Id, cancellationToken))
        {
            throw new ForbiddenAccessException("The main super admin's password can't be reset here.");
        }
        if (!_credentialsEmail.IsAvailable)
        {
            throw new ConflictException(EmailNotSetUpMessage);
        }
        if (user.CredentialDelivery == CredentialDelivery.Pending)
        {
            throw new ConflictException("An email with their sign-in details is already on its way.");
        }

        await _transaction.RunAsync(async () =>
        {
            user.AwaitCredentialEmail();
            await _users.UpdateAsync(user, cancellationToken);
            await _outbox.EnqueueAsync(CredentialsEmailHandler.Kind, user.Id, cancellationToken);
            await _audit.WriteAsync(callerId, "user.credentials_resent", "User", user.Id, new { user.Username }, cancellationToken);
            return true;
        }, cancellationToken);

        return await RespondAsync(user, isProtected: false, cancellationToken);
    }

    public async Task<DashboardUserResponse> ResetTwoFactorAsync(Guid callerId, Guid id, CancellationToken cancellationToken)
    {
        var (caller, user) = await GetManagedUserAsync(callerId, id, PermissionAction.ResetTwoFactor, cancellationToken);
        RefuseOwnAccount(caller, user, "You can't reset your own two-factor sign-in here.");
        // The main super admin's 2FA is reset with the server command instead (see README)
        if (await _superAdminGuard.IsProtectedSuperAdminAsync(user.Id, cancellationToken))
        {
            throw new ForbiddenAccessException("The main super admin's two-factor authentication can't be reset here.");
        }

        await _transaction.RunAsync(async () =>
        {
            user.ResetTwoFactor();
            await _users.UpdateAsync(user, cancellationToken);
            await _recoveryCodes.DeleteAllAsync(user.Id, cancellationToken);
            await _refreshTokens.RevokeAllActiveForUserAsync(user.Id, cancellationToken);
            await _audit.WriteAsync(callerId, "user.2fa_reset", "User", user.Id, new { user.Username }, cancellationToken);
            return user;
        }, cancellationToken);

        return await RespondAsync(user, isProtected: false, cancellationToken);
    }

    private async Task<DashboardUserResponse> ChangeAsync(
        Guid callerId, Guid id, PermissionAction required, string action, string verb, Action<User> change, bool signOut, CancellationToken cancellationToken)
    {
        var (caller, user) = await GetManagedUserAsync(callerId, id, required, cancellationToken);
        RefuseOwnAccount(caller, user, "You can't change your own access.");
        var isProtected = await _superAdminGuard.IsProtectedSuperAdminAsync(user.Id, cancellationToken);
        if (isProtected)
        {
            throw new ForbiddenAccessException($"The main super admin can't be {verb}.");
        }

        change(user);
        await _users.UpdateAsync(user, cancellationToken);
        if (signOut)
        {
            await _refreshTokens.RevokeAllActiveForUserAsync(user.Id, cancellationToken);
        }

        await _audit.WriteAsync(callerId, action, "User", user.Id, new { user.Username }, cancellationToken);
        return await RespondAsync(user, isProtected, cancellationToken);
    }

    private async Task CheckUniqueAsync(string username, string email, Guid? exceptId, CancellationToken cancellationToken)
    {
        var check = new DuplicateCheck();
        await check.AddIfAsync(_users.IsUsernameTakenAsync(username, exceptId, cancellationToken),
            "username", "This username is already taken");
        await check.AddIfAsync(_users.IsEmailTakenAsync(email, exceptId, cancellationToken),
            "email", "A user with this email already exists");
        check.ThrowIfAny();
    }

    private async Task<User> GetCallerAsync(Guid callerId, CancellationToken cancellationToken) =>
        await _users.GetByIdAsync(callerId, cancellationToken)
        ?? throw new ForbiddenAccessException("Unknown user.");

    /// <summary>Returns the caller if their role allows this change to users.</summary>
    private async Task<User> RequireUserPermissionAsync(Guid callerId, PermissionAction required, CancellationToken cancellationToken)
    {
        var caller = await GetCallerAsync(callerId, cancellationToken);
        if (caller.Type == UserType.SuperAdmin)
        {
            return caller;
        }

        if (caller.Type == UserType.Merchant && caller.OrganisationId is not null)
        {
            var grants = await _effectivePermissions.ResolveAsync(caller.Id, caller.OrganisationId, cancellationToken);
            if (grants.TryGetValue(DashboardResources.Users, out var mask) && mask.Has(required))
            {
                return caller;
            }
        }

        throw new ForbiddenAccessException("You don't have permission to change users.");
    }

    /// <summary>
    /// Loads a user the caller may change: one of their own merchant or of a merchant it
    /// onboarded. Anyone else is reported as not found, so nobody can discover who exists.
    /// </summary>
    private async Task<(User Caller, User Target)> GetManagedUserAsync(Guid callerId, Guid id, PermissionAction required, CancellationToken cancellationToken)
    {
        var caller = await RequireUserPermissionAsync(callerId, required, cancellationToken);
        var target = await GetUserAsync(id, cancellationToken);
        if (caller.Type == UserType.SuperAdmin)
        {
            return (caller, target);
        }

        var scope = await _scope.UserMerchantIdsAsync(caller, cancellationToken);
        if (target.Type != UserType.Merchant || target.OrganisationId is not { } targetMerchant
            || scope is null || !scope.Contains(targetMerchant))
        {
            throw new NotFoundException("User not found.");
        }

        // Branch and outlet managers only reach users placed within what they see
        var org = await _places.OfAsync(caller, cancellationToken);
        if (org.IsNarrowed)
        {
            var visible = OrgScopeService.UserPlacesOf(org);
            var targetPlace = (await PlacesOfAsync([target.Id], cancellationToken)).GetValueOrDefault(target.Id);
            if (targetPlace is null || !visible.Contains(targetPlace.OutletId ?? targetPlace.BranchId ?? Guid.Empty))
            {
                throw new NotFoundException("User not found.");
            }
        }

        var callerGrants = await _effectivePermissions.ResolveAsync(caller.Id, caller.OrganisationId, cancellationToken);
        var targetGrants = await _effectivePermissions.ResolveAsync(target.Id, target.OrganisationId, cancellationToken);
        if (!IsWithin(targetGrants, callerGrants))
        {
            throw new ForbiddenAccessException("You can't change a user who has more access than you.");
        }

        return (caller, target);
    }

    /// <summary>True when the caller holds every permission in this role.</summary>
    private async Task<bool> IsWithinCallerAsync(User caller, Role role, CancellationToken cancellationToken)
    {
        if (caller.Type == UserType.SuperAdmin)
        {
            return true;
        }

        var permissions = await _permissions.GetAllAsync(cancellationToken);
        var roleGrants = (await _rolePermissions.GetByRoleAsync(role.Id, cancellationToken))
            .Join(permissions, g => g.PermissionId, p => p.Id, (g, p) => (p.Code, g.AllowedActions))
            .ToDictionary(g => g.Code, g => g.AllowedActions);
        var callerGrants = await _effectivePermissions.ResolveAsync(caller.Id, caller.OrganisationId, cancellationToken);
        return IsWithin(roleGrants, callerGrants);
    }

    private static bool IsWithin(
        IReadOnlyDictionary<string, PermissionAction> grants,
        IReadOnlyDictionary<string, PermissionAction> limit) =>
        grants.All(g => (g.Value & ~limit.GetValueOrDefault(g.Key, PermissionAction.None)) == PermissionAction.None);

    /// <summary>Stops people removing their own access, so a merchant keeps someone in charge.</summary>
    private static void RefuseOwnAccount(User caller, User target, string message)
    {
        if (caller.Id == target.Id)
        {
            throw new ForbiddenAccessException(message);
        }
    }

    private async Task<(Tenant Organisation, Role Role)> GetBankPlacementAsync(CreateDashboardUserRequest request, CancellationToken cancellationToken)
    {
        var bank = request.BankId is { } bankId ? await _tenants.GetByIdAsync(bankId, cancellationToken) : null;
        if (bank is null || bank.Type != TenantType.Bank)
        {
            throw new ConflictException(new Dictionary<string, string> { ["bankId"] = "Select an existing bank" });
        }

        var role = await _roles.GetByCodeAsync(DashboardRoles.Bank, tenantId: null, cancellationToken)
            ?? throw new InvalidOperationException("The bank role has not been seeded.");
        // Like the merchant roles: a deactivated role takes no new users
        if (!role.IsActive)
        {
            throw new ConflictException(new Dictionary<string, string> { ["root"] = "The Bank role is deactivated. Activate it on the Roles page first." });
        }
        return (bank, role);
    }

    private async Task<(Tenant Organisation, Role Role)> GetMerchantPlacementAsync(User caller, CreateDashboardUserRequest request, CancellationToken cancellationToken)
    {
        var isSuperAdmin = caller.Type == UserType.SuperAdmin;
        var merchantId = isSuperAdmin ? request.MerchantId : request.MerchantId ?? caller.OrganisationId;
        if (!isSuperAdmin)
        {
            var scope = await _scope.UserMerchantIdsAsync(caller, cancellationToken);
            if (merchantId is not { } wanted || scope is null || !scope.Contains(wanted))
            {
                throw new ForbiddenAccessException("You can only add users to your own merchant or the merchants it onboarded.");
            }
        }
        var merchant = merchantId is { } id ? await _tenants.GetByIdAsync(id, cancellationToken) : null;
        if (merchant is null || merchant.Type != TenantType.Merchant)
        {
            throw new ConflictException(new Dictionary<string, string> { ["merchantId"] = "Select an existing merchant" });
        }

        // A merchant still being onboarded can't have users yet
        if (merchant.OnboardingStatus is MerchantOnboardingStatus.Draft or MerchantOnboardingStatus.Submitted)
        {
            throw new ConflictException(new Dictionary<string, string>
            {
                ["merchantId"] = "This merchant hasn't finished onboarding yet"
            });
        }

        return (merchant, await GetMerchantRoleAsync(caller, request.RoleCode, cancellationToken));
    }

    /// <summary>
    /// Only active merchant roles can be given here, so nobody can be made a super admin, and
    /// nobody can give a role with more access than their own.
    /// </summary>
    private async Task<Role> GetMerchantRoleAsync(User caller, string? roleCode, CancellationToken cancellationToken)
    {
        var role = roleCode is not null && DashboardRoles.IsForMerchants(roleCode)
            ? await _roles.GetByCodeAsync(roleCode, tenantId: null, cancellationToken)
            : null;
        if (role is null || !role.IsActive)
        {
            throw new ConflictException(new Dictionary<string, string> { ["roleCode"] = "Select a role from the list" });
        }

        if (!await IsWithinCallerAsync(caller, role, cancellationToken))
        {
            throw new ForbiddenAccessException("You can't give a role with more access than your own.");
        }

        return role;
    }

    private async Task<User> GetUserAsync(Guid id, CancellationToken cancellationToken) =>
        await _users.GetByIdAsync(id, cancellationToken)
        ?? throw new NotFoundException("User not found.");

    private async Task<Guid?> GetProtectedSuperAdminIdAsync(IEnumerable<User> users, CancellationToken cancellationToken)
    {
        foreach (var user in users.Where(u => u.Type == UserType.SuperAdmin))
        {
            if (await _superAdminGuard.IsProtectedSuperAdminAsync(user.Id, cancellationToken))
            {
                return user.Id;
            }
        }
        return null;
    }

    private async Task<DashboardUserResponse> RespondAsync(User user, bool isProtected, CancellationToken cancellationToken)
    {
        var roles = await _userRoles.GetAssignedRolesAsync([user.Id], cancellationToken);
        var places = await PlacesOfAsync([user.Id], cancellationToken);
        return ToResponse(user, isProtected, roles.GetValueOrDefault(user.Id), places.GetValueOrDefault(user.Id));
    }

    /// <summary>Each user's place (branch, or outlet and its branch), for those placed somewhere.</summary>
    private async Task<IReadOnlyDictionary<Guid, PlaceDetails>> PlacesOfAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var placements = await _places.PlacementsOfUsersAsync(userIds, cancellationToken);
        var details = await _places.DetailsAsync(placements.Values, cancellationToken);
        return placements.Where(p => details.ContainsKey(p.Value)).ToDictionary(p => p.Key, p => details[p.Value]);
    }

    /// <summary>Where a merchant user works, or field errors (OrgScopeService.PlaceForAsync).</summary>
    private async Task<Guid?> PlaceForAsync(User caller, Guid merchantId, Guid? branchId, Guid? outletId, CancellationToken cancellationToken)
    {
        var (placeId, errors) = await _places.PlaceForAsync(
            await _places.OfAsync(caller, cancellationToken), merchantId, branchId, outletId, cancellationToken);
        return errors is null ? placeId : throw new ConflictException(errors);
    }

    private DashboardUserResponse ToResponse(User user, bool isProtected, AssignedRole? role, PlaceDetails? place = null) => new(
        user.Id,
        user.Username,
        user.FirstName,
        user.MiddleName,
        user.LastName,
        user.PhoneNumber ?? "",
        user.Email,
        UserTypeNames.Of(user.Type),
        user.Type == UserType.Bank ? user.OrganisationId : null,
        user.Type == UserType.Merchant ? user.OrganisationId : null,
        user.Status == UserStatus.Active ? StatusValues.Active : StatusValues.Inactive,
        user.IsLockedAt(_time.GetUtcNow().UtcDateTime),
        isProtected,
        user.TwoFactorEnabled,
        role?.Code,
        role?.Name,
        place?.BranchId,
        place?.BranchName,
        place?.OutletId,
        place?.OutletName,
        CredentialDeliveryNames.Of(user.CredentialDelivery));
}
