using Microsoft.AspNetCore.Identity;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Organisations;
using PermissionApp.Application.Features.Roles;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Users;

/// <summary>
/// Users page rules:
/// - Bank and merchant users only ever see their own organisation's users.
/// - Only the super admin changes anything (enforced by permissions on the endpoints, and
///   again here).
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
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly ITransactionRunner _transaction;
    private readonly IAuditLog _audit;
    private readonly TimeProvider _time;

    public DashboardUserService(
        IUserRepository users,
        ITenantRepository tenants,
        IUserTenantRepository userTenants,
        IUserRoleRepository userRoles,
        IRoleRepository roles,
        IRefreshTokenRepository refreshTokens,
        IRecoveryCodeRepository recoveryCodes,
        ISuperAdminGuard superAdminGuard,
        IPasswordHasher<User> passwordHasher,
        ITransactionRunner transaction,
        IAuditLog audit,
        TimeProvider time)
    {
        _users = users;
        _tenants = tenants;
        _userTenants = userTenants;
        _userRoles = userRoles;
        _roles = roles;
        _refreshTokens = refreshTokens;
        _recoveryCodes = recoveryCodes;
        _superAdminGuard = superAdminGuard;
        _passwordHasher = passwordHasher;
        _transaction = transaction;
        _audit = audit;
        _time = time;
    }

    public async Task<DashboardUserPage> ListAsync(
        Guid callerId, string? type, Guid? merchantId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var caller = await GetCallerAsync(callerId, cancellationToken);
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        // Bank and merchant users are pinned to their own organisation, whatever they ask for
        Guid? organisationId = caller.Type == UserType.SuperAdmin ? merchantId : caller.OrganisationId;

        var result = await _users.SearchAsync(new UserSearch(UserTypeNames.Parse(type), organisationId, page, pageSize), cancellationToken);
        var protectedId = await GetProtectedSuperAdminIdAsync(result.Items, cancellationToken);
        var roles = await _userRoles.GetAssignedRolesAsync(result.Items.Select(u => u.Id).ToList(), cancellationToken);
        var items = result.Items.Select(u => ToResponse(u, u.Id == protectedId, roles.GetValueOrDefault(u.Id))).ToList();
        return new DashboardUserPage(items, page, pageSize, result.Total, result.ActiveCount);
    }

    /// <summary>The roles a merchant user can be given, strongest first.</summary>
    public static IReadOnlyList<DashboardRoleOption> ListMerchantRoles() =>
        DashboardRoles.MerchantRoles.Select(r => new DashboardRoleOption(r.Code, r.Name, r.Description)).ToList();

    /// <summary>
    /// Gives a merchant user a different role. A user holds one role, so this replaces what
    /// they had. It applies at once, because permissions are read on every request.
    /// </summary>
    public async Task<DashboardUserResponse> ChangeRoleAsync(Guid callerId, Guid id, ChangeUserRoleRequest request, CancellationToken cancellationToken)
    {
        await RequireSuperAdminAsync(callerId, cancellationToken);
        var user = await GetUserAsync(id, cancellationToken);
        if (user.Type != UserType.Merchant || user.OrganisationId is not { } merchantId)
        {
            throw new ForbiddenAccessException("Only merchant users can be given a role here.");
        }

        if (DashboardRoles.MerchantRoles.All(r => r.Code != request.RoleCode))
        {
            throw new ConflictException(new Dictionary<string, string> { ["roleCode"] = "Select a role from the list" });
        }

        var role = await _roles.GetByCodeAsync(request.RoleCode, tenantId: null, cancellationToken)
            ?? throw new InvalidOperationException($"The {request.RoleCode} role has not been seeded.");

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
        await RequireSuperAdminAsync(callerId, cancellationToken);

        // Only bank users are created here (the validator says so too; this is the backstop)
        if (UserTypeNames.Parse(request.UserType) != UserType.Bank || request.BankId is null)
        {
            throw new ForbiddenAccessException("Only bank users can be created here.");
        }

        var bank = await _tenants.GetByIdAsync(request.BankId.Value, cancellationToken);
        if (bank is null || bank.Type != TenantType.Bank)
        {
            throw new ConflictException(new Dictionary<string, string> { ["bankId"] = "Select an existing bank" });
        }

        var email = request.Email.Trim().ToLowerInvariant();
        var username = request.Username.Trim();
        await CheckUniqueAsync(username, email, exceptId: null, cancellationToken);

        var bankRole = await _roles.GetByCodeAsync(DashboardRoles.Bank, tenantId: null, cancellationToken)
            ?? throw new InvalidOperationException("The bank role has not been seeded.");
        var temporaryPassword = TemporaryPassword.Generate();

        var user = await _transaction.RunAsync(async () =>
        {
            var user = new User(username, email, "pending", request.FirstName.Trim(), request.LastName.Trim(),
                request.PhoneNumber, UserType.Bank, bank.Id, request.MiddleName?.Trim());
            user.SetTemporaryPassword(_passwordHasher.HashPassword(user, temporaryPassword));
            user.SetActive(request.Status == StatusValues.Active);
            await _users.AddAsync(user, cancellationToken);
            await _userTenants.AddAsync(new UserTenant(user.Id, bank.Id, isDefault: true, isActive: true), cancellationToken);
            await _userRoles.AddAsync(new UserRole(user.Id, bank.Id, bankRole.Id), cancellationToken);

            await _audit.WriteAsync(callerId, "user.created", "User", user.Id,
                new { user.Username, user.Email, Type = UserTypeNames.Bank, BankId = bank.Id, request.Status }, cancellationToken);
            return user;
        }, cancellationToken);

        return new CreatedDashboardUserResponse(await RespondAsync(user, isProtected: false, cancellationToken), temporaryPassword);
    }

    public async Task<DashboardUserResponse> UpdateAsync(Guid callerId, Guid id, UpdateDashboardUserRequest request, CancellationToken cancellationToken)
    {
        await RequireSuperAdminAsync(callerId, cancellationToken);
        var user = await GetUserAsync(id, cancellationToken);
        var isProtected = await _superAdminGuard.IsProtectedSuperAdminAsync(user.Id, cancellationToken);
        var active = request.Status == StatusValues.Active;
        if (isProtected && !active)
        {
            throw new ForbiddenAccessException("The main super admin can't be deactivated.");
        }

        var email = request.Email.Trim().ToLowerInvariant();
        var username = request.Username.Trim();
        await CheckUniqueAsync(username, email, exceptId: user.Id, cancellationToken);

        var wasActive = user.Status == UserStatus.Active;
        user.UpdateDetails(username, email, request.FirstName.Trim(), request.MiddleName?.Trim(), request.LastName.Trim(), request.PhoneNumber);
        user.SetActive(active);
        await _users.UpdateAsync(user, cancellationToken);
        if (wasActive && !active)
        {
            await _refreshTokens.RevokeAllActiveForUserAsync(user.Id, cancellationToken);
        }

        await _audit.WriteAsync(callerId, "user.updated", "User", user.Id,
            new { user.Username, user.Email, user.FirstName, user.MiddleName, user.LastName, user.PhoneNumber, request.Status }, cancellationToken);
        return await RespondAsync(user, isProtected, cancellationToken);
    }

    public Task<DashboardUserResponse> LockAsync(Guid callerId, Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(callerId, id, "user.locked", "locked", user => user.LockIndefinitely(), signOut: true, cancellationToken);

    public Task<DashboardUserResponse> UnlockAsync(Guid callerId, Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(callerId, id, "user.unlocked", "unlocked", user =>
        {
            var now = _time.GetUtcNow().UtcDateTime;
            if (user.IsLockedAt(now)) user.Unlock(now);
        }, signOut: false, cancellationToken);

    public Task<DashboardUserResponse> ActivateAsync(Guid callerId, Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(callerId, id, "user.activated", "activated", user => user.SetActive(true), signOut: false, cancellationToken);

    public Task<DashboardUserResponse> DeactivateAsync(Guid callerId, Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(callerId, id, "user.deactivated", "deactivated", user => user.SetActive(false), signOut: true, cancellationToken);

    /// <summary>
    /// Replaces the user's password with a new temporary one and signs them out everywhere.
    /// The password is returned once for the admin to pass on; only its hash is stored.
    /// A lockout from wrong passwords is cleared, but an admin lock stays.
    /// </summary>
    public async Task<CreatedDashboardUserResponse> ResetPasswordAsync(Guid callerId, Guid id, CancellationToken cancellationToken)
    {
        await RequireSuperAdminAsync(callerId, cancellationToken);
        var user = await GetUserAsync(id, cancellationToken);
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
    public async Task<DashboardUserResponse> ResetTwoFactorAsync(Guid callerId, Guid id, CancellationToken cancellationToken)
    {
        await RequireSuperAdminAsync(callerId, cancellationToken);
        var user = await GetUserAsync(id, cancellationToken);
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
        Guid callerId, Guid id, string action, string verb, Action<User> change, bool signOut, CancellationToken cancellationToken)
    {
        await RequireSuperAdminAsync(callerId, cancellationToken);
        var user = await GetUserAsync(id, cancellationToken);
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

    private async Task RequireSuperAdminAsync(Guid callerId, CancellationToken cancellationToken)
    {
        var caller = await GetCallerAsync(callerId, cancellationToken);
        if (caller.Type != UserType.SuperAdmin)
        {
            throw new ForbiddenAccessException("Only the super admin can change users.");
        }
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
        return ToResponse(user, isProtected, roles.GetValueOrDefault(user.Id));
    }

    private DashboardUserResponse ToResponse(User user, bool isProtected, AssignedRole? role) => new(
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
        role?.Name);
}
