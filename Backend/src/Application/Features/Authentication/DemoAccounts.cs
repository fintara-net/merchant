using Microsoft.Extensions.Options;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Authentication;

/// <summary>Settings section "Demo": accounts used to show the dashboard to others (UAT).</summary>
public sealed class DemoAccountSettings
{
    public const string SectionName = "Demo";

    /// <summary>
    /// Usernames that may sign in without two-factor authentication. Empty by default; set only in
    /// the server's own settings, and removed (plus a restart) to switch it off.
    /// </summary>
    public string[] Usernames { get; set; } = [];

    /// <summary>The demo merchant created on startup, when its password is set</summary>
    public DemoMerchantSettings Merchant { get; set; } = new();
}

/// <summary>
/// Settings "Demo:Merchant". With a password set, startup creates this merchant (active, no
/// terminals) and its Merchant Admin user once, and the user is a demo account (no 2FA).
/// </summary>
public sealed class DemoMerchantSettings
{
    public string Name { get; set; } = "Kingsway Mobiles";
    public string Code { get; set; } = "MER00217";
    /// <summary>A valid Nepal mobile number, for receipts</summary>
    public string Phone { get; set; } = "9801234567";
    /// <summary>Shown on receipts only: merchants have no address field yet</summary>
    public string Address { get; set; } = "Durbar Marg (Kingsway), Kathmandu";
    public string Username { get; set; } = "demo-merchant";
    public string Email { get; set; } = "demo-merchant@demo.local";

    /// <summary>Empty (the default) means no demo merchant is created</summary>
    public string Password { get; set; } = "";

    public bool Enabled => !string.IsNullOrWhiteSpace(Password);
}

/// <summary>
/// Which accounts are demo accounts. A demo account isn't made to set up two-factor sign-in
/// (it still can), so it signs in with a password alone; the dashboard labels it.
/// </summary>
public sealed class DemoAccounts(IOptions<DemoAccountSettings> options)
{
    public IReadOnlyList<string> Usernames { get; } = options.Value.Usernames
        .Append(options.Value.Merchant.Enabled ? options.Value.Merchant.Username : null)
        // The demo merchant's other users (DemoOrganisationSeeder), with it
        .Concat(options.Value.Merchant.Enabled ? DemoOrganisationSeeder.Users.Select(u => u.Username) : [])
        .Where(u => !string.IsNullOrWhiteSpace(u))
        .Select(u => u!.Trim())
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    public bool IsDemo(User user) =>
        Usernames.Any(u => string.Equals(u, user.Username, StringComparison.OrdinalIgnoreCase));

    /// <summary>The demo merchant's address, when this is the demo merchant (merchants have no address field yet)</summary>
    public string? AddressFor(string merchantCode) =>
        options.Value.Merchant.Enabled
        && string.Equals(merchantCode, options.Value.Merchant.Code.Trim(), StringComparison.OrdinalIgnoreCase)
            ? options.Value.Merchant.Address
            : null;

    /// <summary>Everyone must set up two-factor sign-in, except demo accounts</summary>
    public bool RequiresTwoFactor(User user) => !IsDemo(user);
}
