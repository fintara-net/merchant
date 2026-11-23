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
}

/// <summary>
/// Which accounts are demo accounts. A demo account isn't made to set up two-factor sign-in
/// (it still can), so it signs in with a password alone; the dashboard labels it.
/// </summary>
public sealed class DemoAccounts(IOptions<DemoAccountSettings> options)
{
    public IReadOnlyList<string> Usernames { get; } = options.Value.Usernames
        .Where(u => !string.IsNullOrWhiteSpace(u))
        .Select(u => u.Trim())
        .ToList();

    public bool IsDemo(User user) =>
        Usernames.Any(u => string.Equals(u, user.Username, StringComparison.OrdinalIgnoreCase));

    /// <summary>Everyone must set up two-factor sign-in, except demo accounts</summary>
    public bool RequiresTwoFactor(User user) => !IsDemo(user);
}
