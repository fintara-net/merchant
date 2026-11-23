using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Roles;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Authentication;

public enum DemoSeedOutcome
{
    /// <summary>No password in the settings: nothing to do</summary>
    Skipped,
    /// <summary>The merchant and its user were already there, and were left as they are</summary>
    AlreadyThere,
    Created
}

/// <summary>
/// Creates the demo merchant (settings "Demo:Merchant") on startup: an active merchant with no
/// terminals, so it never shows real transactions, and its Merchant Admin user with the password
/// from the settings. Only ever adds what is missing; never changes or removes anything.
/// </summary>
public sealed class DemoMerchantSeeder(
    IOptions<DemoAccountSettings> options,
    ITenantRepository tenants,
    IUserRepository users,
    IUserTenantRepository userTenants,
    IUserRoleRepository userRoles,
    IRoleRepository roles,
    IPasswordHasher<User> passwordHasher,
    ITransactionRunner transaction,
    ILogger<DemoMerchantSeeder> logger)
{
    // Placeholders the onboarding forms would ask for; the demo store has no real company
    private const string DemoPan = "000000000";
    private const string DemoPhone = "9800000000";

    public async Task<DemoSeedOutcome> SeedAsync(CancellationToken cancellationToken = default)
    {
        var settings = options.Value.Merchant;
        if (!settings.Enabled)
        {
            return DemoSeedOutcome.Skipped;
        }
        if (settings.Password.Length < 12)
        {
            throw new InvalidOperationException("Demo:Merchant:Password must be at least 12 characters.");
        }

        var code = settings.Code.Trim().ToUpperInvariant();
        var username = settings.Username.Trim();
        var email = settings.Email.Trim().ToLowerInvariant();
        var created = false;

        var merchant = (await tenants.GetByTypeAsync(TenantType.Merchant, cancellationToken))
            .FirstOrDefault(t => t.Code == code);
        if (merchant is null)
        {
            merchant = Tenant.CreateMerchant(settings.Name.Trim(), code, DemoPan, DemoPhone, email);
            await tenants.AddAsync(merchant, cancellationToken);
            logger.LogWarning("Created the demo merchant {Name} ({Code})", merchant.Name, code);
            created = true;
        }

        if (await users.GetByUsernameAsync(username, cancellationToken) is not null)
        {
            return created ? DemoSeedOutcome.Created : DemoSeedOutcome.AlreadyThere;
        }
        if (await users.IsEmailTakenAsync(email, cancellationToken: cancellationToken))
        {
            logger.LogWarning("Demo user {Username} not created: the email {Email} is already used", username, email);
            return created ? DemoSeedOutcome.Created : DemoSeedOutcome.AlreadyThere;
        }

        var role = await roles.GetByCodeAsync(DashboardRoles.Merchant, tenantId: null, cancellationToken)
            ?? throw new InvalidOperationException("The Merchant Admin role must be seeded before the demo merchant.");

        await transaction.RunAsync(async () =>
        {
            var user = new User(username, email, "pending", "Demo", "Merchant", phoneNumber: null,
                UserType.Merchant, merchant.Id);
            user.SetPasswordHash(passwordHasher.HashPassword(user, settings.Password));
            await users.AddAsync(user, cancellationToken);
            await userTenants.AddAsync(new UserTenant(user.Id, merchant.Id, isDefault: true, isActive: true), cancellationToken);
            await userRoles.AddAsync(new UserRole(user.Id, merchant.Id, role.Id), cancellationToken);
            return user;
        }, cancellationToken);

        logger.LogWarning("Created the demo user {Username} (Merchant Admin of {Code}); it signs in without two-factor",
            username, code);
        return DemoSeedOutcome.Created;
    }
}
