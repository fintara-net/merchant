using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Organisations;
using PermissionApp.Application.Features.Organisations.Places;
using PermissionApp.Application.Features.Roles;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Authentication;

/// <summary>
/// Demo only (settings "Demo:Merchant", runs after DemoMerchantSeeder): gives the demo merchant two
/// branches of two outlets each, one demo terminal per outlet, and a user for each place a merchant
/// user can work: a Manager at Branch A, a Manager at Outlet A1 and a Viewer for the whole merchant. They
/// share the demo password and sign in without two-factor (DemoAccounts).
/// Only adds: a merchant that already has branches keeps them; an existing username is left alone.
/// </summary>
public sealed class DemoOrganisationSeeder(
    IOptions<DemoAccountSettings> options,
    IUserRepository users,
    IUserTenantRepository userTenants,
    IUserRoleRepository userRoles,
    IRoleRepository roles,
    IMerchantOnboardingStore onboarding,
    IOrgPlaceStore places,
    IPasswordHasher<User> passwordHasher,
    ITransactionRunner transaction,
    ILogger<DemoOrganisationSeeder> logger)
{
    /// <summary>The demo users below the Merchant Admin: username, name, role, and their place ("Branch/Outlet").</summary>
    public static readonly IReadOnlyList<(string Username, string FirstName, string LastName, string Role, string? Place)> Users =
    [
        ("demo-branch-manager", "Branch A", "Manager", DashboardRoles.MerchantManager, "Branch A"),
        ("demo-outlet-manager", "Outlet A1", "Manager", DashboardRoles.MerchantManager, "Branch A/Outlet A1"),
        ("demo-viewer", "Kingsway", "Viewer", DashboardRoles.MerchantViewer, null),
    ];

    private static readonly IReadOnlyList<BranchInput> Structure =
    [
        new(null, "Branch A", "9801234501",
        [
            new(null, "Outlet A1", "9801234511", ["DEMO-TID-A1"]),
            new(null, "Outlet A2", "9801234512", ["DEMO-TID-A2"]),
        ]),
        new(null, "Branch B", "9801234502",
        [
            new(null, "Outlet B1", "9801234521", ["DEMO-TID-B1"]),
            new(null, "Outlet B2", "9801234522", ["DEMO-TID-B2"]),
        ]),
    ];

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var settings = options.Value.Merchant;
        if (!settings.Enabled) return;
        var admin = await users.GetByUsernameAsync(settings.Username.Trim(), cancellationToken);
        if (admin?.OrganisationId is not { } merchantId) return;

        // Branches and outlets, once
        var existing = await places.PlacesOfAsync(merchantId, cancellationToken);
        if (existing.Count == 0)
        {
            var tids = Structure.SelectMany(b => b.Outlets!).SelectMany(o => o.Terminals!).ToList();
            var taken = await onboarding.FindTerminalsUsedElsewhereAsync(merchantId, tids, cancellationToken);
            var structure = taken.Count == 0 ? Structure : Structure
                .Select(b => b with { Outlets = b.Outlets!.Select(o => o with { Terminals = o.Terminals!.Except(taken).ToList() }).ToList() })
                .ToList();
            await onboarding.SaveOutletsAsync(merchantId, structure, cancellationToken);
            existing = await places.PlacesOfAsync(merchantId, cancellationToken);
            logger.LogWarning("Gave the demo merchant {Count} branches and outlets", existing.Count);
        }

        string PathOf(OrgPlace p) => p.BranchId is { } b ? $"{existing.FirstOrDefault(x => x.Id == b)?.Name}/{p.Name}" : p.Name;

        foreach (var (username, firstName, lastName, roleCode, placePath) in Users)
        {
            if (await users.GetByUsernameAsync(username, cancellationToken) is not null) continue;
            var email = $"{username}@demo.local";
            if (await users.IsEmailTakenAsync(email, cancellationToken: cancellationToken))
            {
                logger.LogWarning("Demo user {Username} not created: the email {Email} is already used", username, email);
                continue;
            }
            var role = await roles.GetByCodeAsync(roleCode, tenantId: null, cancellationToken);
            var place = placePath is null ? null : existing.FirstOrDefault(p => PathOf(p) == placePath);
            if (role is null || (placePath is not null && place is null))
            {
                logger.LogWarning("Demo user {Username} not created: its role or place is missing", username);
                continue;
            }

            await transaction.RunAsync(async () =>
            {
                var user = new User(username, email, "pending", firstName, lastName, phoneNumber: null, UserType.Merchant, merchantId);
                user.SetPasswordHash(passwordHasher.HashPassword(user, settings.Password));
                await users.AddAsync(user, cancellationToken);
                await userTenants.AddAsync(new UserTenant(user.Id, merchantId, isDefault: true, isActive: true), cancellationToken);
                await userRoles.AddAsync(new UserRole(user.Id, merchantId, role.Id), cancellationToken);
                if (place is not null) await places.SetPlaceAsync(user.Id, merchantId, place.Id, cancellationToken);
                return user;
            }, cancellationToken);
            logger.LogWarning("Created the demo user {Username} ({Role}); it signs in without two-factor", username, role.Name);
        }
    }
}
