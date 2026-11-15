using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Application.Features.Users;
using Serilog;

namespace PermissionApp.WebApi;

/// <summary>
/// One-off commands run on the server instead of starting the API, for when nobody can
/// sign in to fix things in the dashboard:
///   dotnet run --project src/WebApi -- reset-2fa &lt;username&gt;
/// </summary>
public static class ServerCommands
{
    /// <summary>Runs the command in <paramref name="args"/>, if there is one. Returns false to start the API as usual.</summary>
    public static async Task<bool> TryRunAsync(string[] args, IServiceProvider services)
    {
        switch (args)
        {
            case ["reset-2fa", var username]:
                Environment.ExitCode = await ResetTwoFactorAsync(services, username) ? 0 : 1;
                return true;
            case ["reset-2fa", ..]:
                Log.Error("Usage: reset-2fa <username>");
                Environment.ExitCode = 1;
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Removes a user's authenticator and recovery codes and signs them out everywhere. Meant for
    /// the main super admin, who can't be reset from the dashboard.
    /// </summary>
    private static async Task<bool> ResetTwoFactorAsync(IServiceProvider rootServices, string username)
    {
        using var scope = rootServices.CreateScope();
        var services = scope.ServiceProvider;
        var users = services.GetRequiredService<IUserRepository>();

        var user = await users.GetByLoginAsync(username);
        if (user is null)
        {
            Log.Error("No user called {Username}", username);
            return false;
        }

        await services.GetRequiredService<ITransactionRunner>().RunAsync(async () =>
        {
            user.ResetTwoFactor();
            await users.UpdateAsync(user);
            await services.GetRequiredService<IRecoveryCodeRepository>().DeleteAllAsync(user.Id);
            await services.GetRequiredService<IRefreshTokenRepository>().RevokeAllActiveForUserAsync(user.Id);
            await services.GetRequiredService<IAuditLog>().WriteAsync(
                user.Id, "user.2fa_reset", "User", user.Id, new { user.Username, via = "server command" });
            return true;
        });

        Log.Information("Two-factor authentication reset for {Username}. They will set it up again at their next sign-in.", user.Username);
        return true;
    }
}
