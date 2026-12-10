using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Tests.Support;
using PermissionApp.WebApi.Controllers;

namespace PermissionApp.Tests.Authentication;

/// <summary>
/// TwoFactor:Enabled switches 2FA off for everyone: password-only sign-in, no checks before
/// changes. Saved authenticators are kept and used again once it's switched back on.
/// </summary>
public sealed class TwoFactorFlagTests : IDisposable
{
    private readonly AuthHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task When_off_an_enrolled_super_admin_signs_in_with_only_a_password()
    {
        var admin = await _h.AddSuperAdminAsync();
        await _h.EnableTwoFactorAsync(admin);
        _h.TwoFactorSettings.Enabled = false;

        var outcome = await _h.Login.Handle(new LoginRequest("admin", AuthHarness.Password), Ct);

        Assert.NotNull(outcome.Session);
        Assert.Null(outcome.Challenge);
    }

    [Fact]
    public async Task When_off_changes_need_no_check()
    {
        var admin = await _h.AddSuperAdminAsync();
        _h.TwoFactorSettings.Enabled = false;
        var session = await _h.SignInAsync("admin");

        Assert.Equal(StepUpOutcome.Allowed, await _h.StepUp.CheckAsync(admin.Id, AuthHarness.SessionIdOf(session), Ct));
    }

    [Fact]
    public async Task When_off_setting_up_or_verifying_is_refused()
    {
        var admin = await _h.AddSuperAdminAsync();
        _h.TwoFactorSettings.Enabled = false;
        var session = await _h.SignInAsync("admin");

        var setup = await Assert.ThrowsAsync<ConflictException>(() => _h.TwoFactor.BeginSetupAsync(admin.Id, null, Ct));
        Assert.Equal(TwoFactorPolicy.DisabledMessage, setup.Message);
        await Assert.ThrowsAsync<ConflictException>(() => _h.TwoFactor.ConfirmSetupAsync(admin.Id, null, "123456", Ct));
        await Assert.ThrowsAsync<ConflictException>(() => _h.TwoFactor.VerifyAsync(admin.Id, null,
            AuthHarness.SessionIdOf(session), new VerifyTwoFactorBody("123456", null), Ct));
    }

    [Fact]
    public async Task Switching_it_back_on_uses_the_saved_authenticator_again()
    {
        var admin = await _h.AddSuperAdminAsync();
        var secret = await _h.EnableTwoFactorAsync(admin);
        var stored = admin.TwoFactorSecret;
        _h.TwoFactorSettings.Enabled = false;
        await _h.SignInAsync("admin");

        _h.TwoFactorSettings.Enabled = true;
        var outcome = await _h.Login.Handle(new LoginRequest("admin", AuthHarness.Password), Ct);

        Assert.Equal(stored, admin.TwoFactorSecret);
        Assert.NotNull(outcome.Challenge);
        var session = await _h.TwoFactorLogin.Handle(new TwoFactorLoginRequest(outcome.Challenge.Ticket, _h.CurrentCode(secret), null), Ct);
        Assert.Equal(StepUpOutcome.Allowed, await _h.StepUp.CheckAsync(admin.Id, AuthHarness.SessionIdOf(session), Ct));
    }

    [Fact]
    public void A_loud_warning_is_logged_at_startup_when_off()
    {
        var logs = new CapturingLoggerProvider();
        var logger = logs.Factory().CreateLogger("Startup");

        TwoFactorPolicy.WarnIfDisabled(new TwoFactorSettings { Enabled = false }, logger);

        var line = Assert.Single(logs.Lines);
        Assert.StartsWith("Warning", line);
        Assert.Contains("TWO-FACTOR AUTHENTICATION IS OFF", line);
    }

    [Fact]
    public void Nothing_is_logged_when_on()
    {
        var logs = new CapturingLoggerProvider();

        TwoFactorPolicy.WarnIfDisabled(new TwoFactorSettings { Enabled = true }, logs.Factory().CreateLogger("Startup"));

        Assert.Empty(logs.Lines);
    }

    [Fact]
    public void It_is_on_unless_the_settings_say_otherwise()
    {
        var settings = new TwoFactorSettings();

        Assert.True(settings.Enabled);
        Assert.Equal(10, settings.StepUpMinutes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_public_settings_tell_the_dashboard_whether_2fa_is_on(bool enabled)
    {
        _h.TwoFactorSettings.Enabled = enabled;

        var result = Assert.IsType<OkObjectResult>(new ConfigController(_h.Policy).Get());

        Assert.Equal(new PublicConfig(enabled), result.Value);
    }
}
