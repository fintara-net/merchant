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
/// from the settings. The demo merchant's name, code and phone follow the settings (an existing one
/// is renamed); the user, its password and everything else are only ever added, never changed.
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
    // A placeholder the onboarding forms would ask for; the demo store has no real company
    private const string DemoPan = "000000000";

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

        var name = settings.Name.Trim();
        var phone = settings.Phone.Trim();
        var existingUser = await users.GetByUsernameAsync(username, cancellationToken);

        // The demo merchant: by its code, or else the one the demo user already belongs to (so a
        // change of name or code in the settings renames it instead of making a second one)
        var merchants = await tenants.GetByTypeAsync(TenantType.Merchant, cancellationToken);
        // Only a merchant the seeder made (it has the placeholder PAN) or the demo user's own counts:
        // a real merchant that happens to have this code is never touched
        var merchant = merchants.FirstOrDefault(t => existingUser is not null && t.Id == existingUser.OrganisationId)
            ?? merchants.FirstOrDefault(t => t.Code == code && t.PanNumber == DemoPan);
        if (merchant is null && await tenants.IsCodeTakenAsync(code, null, cancellationToken))
        {
            // Never stop the server over the demo: a real merchant already has this code
            logger.LogWarning("Demo merchant not created: the code {Code} is already used by another merchant", code);
            return DemoSeedOutcome.AlreadyThere;
        }
        if (merchant is null)
        {
            merchant = Tenant.CreateMerchant(name, code, DemoPan, phone, email);
            await tenants.AddAsync(merchant, cancellationToken);
            logger.LogWarning("Created the demo merchant {Name} ({Code})", merchant.Name, code);
            created = true;
        }
        else if (merchant.Name != name || merchant.Code != code || merchant.PhoneNumber != phone)
        {
            if (merchant.Code != code && await tenants.IsCodeTakenAsync(code, merchant.Id, cancellationToken))
            {
                logger.LogWarning("Demo merchant not renamed: the code {Code} is already used by another merchant", code);
            }
            else
            {
                logger.LogWarning("Renamed the demo merchant {Old} ({OldCode}) to {Name} ({Code})",
                    merchant.Name, merchant.Code, name, code);
                merchant.UpdateNameCodeAndPhone(name, code, phone);
                await tenants.UpdateAsync(merchant, cancellationToken);
                created = true;
            }
        }

        // The demo user is shown by the merchant's name (e.g. "Kingsway Mobiles") in the top bar
        var (firstName, lastName) = SplitName(name);
        if (existingUser is not null)
        {
            if (existingUser.FirstName != firstName || existingUser.LastName != lastName || existingUser.MiddleName is not null)
            {
                existingUser.UpdateDetails(existingUser.Username, existingUser.Email, firstName, null, lastName,
                    existingUser.PhoneNumber);
                await users.UpdateAsync(existingUser, cancellationToken);
                logger.LogWarning("Renamed the demo user {Username} to {Name}", username, name);
                created = true;
            }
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
            var user = new User(username, email, "pending", firstName, lastName, phoneNumber: null,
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

    /// <summary>"Kingsway Mobiles" → ("Kingsway", "Mobiles"); a one-word name keeps "Store" as the last name</summary>
    private static (string First, string Last) SplitName(string name)
    {
        var space = name.IndexOf(' ');
        return space > 0 ? (name[..space], name[(space + 1)..].Trim()) : (name, "Store");
    }
}
