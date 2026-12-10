using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Authentication.TwoFactor;

/// <summary>
/// When 2FA is asked for. It is optional at sign-in (set up from the user's own page), but anyone
/// who has it types a code when signing in, and every change needs a check from the last
/// <see cref="StepUpWindow"/>. TwoFactor:Enabled = false switches all of it off.
/// </summary>
public sealed class TwoFactorPolicy(IOptions<TwoFactorSettings> settings, DemoAccounts demoAccounts)
{
    public const string DisabledMessage = "Two-factor sign-in is turned off on this server.";

    public bool Enabled => settings.Value.Enabled;

    public TimeSpan StepUpWindow => TimeSpan.FromMinutes(Math.Clamp(settings.Value.StepUpMinutes, 1, 24 * 60));

    /// <summary>Sign-in asks for a code: 2FA is on and the user has set it up</summary>
    public bool AsksCodeAtSignIn(User user) => Enabled && user.TwoFactorEnabled;

    /// <summary>Changes need no 2FA check: 2FA is off, or this is a demo account</summary>
    public bool IsExemptFromStepUp(User user) => !Enabled || demoAccounts.IsDemo(user);

    /// <summary>Said loudly at startup, so a server running without 2FA is noticed</summary>
    public static void WarnIfDisabled(TwoFactorSettings settings, ILogger logger)
    {
        if (settings.Enabled) return;
        logger.LogWarning(
            "TWO-FACTOR AUTHENTICATION IS OFF (TwoFactor:Enabled = false): everyone, the super admin included, " +
            "signs in with a password alone and makes changes without a 2FA check. Use this only for local development.");
    }
}
