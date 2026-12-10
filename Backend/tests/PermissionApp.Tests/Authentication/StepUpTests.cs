using System.IdentityModel.Tokens.Jwt;
using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Tests.Authentication;

/// <summary>
/// 2FA is optional at sign-in, but changing anything needs a 2FA check from the last few minutes
/// (TwoFactor:StepUpMinutes). Reads never do.
/// </summary>
public sealed class StepUpTests : IDisposable
{
    private readonly AuthHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<StepUpOutcome> CheckAsync(User user, LoginResult session) =>
        _h.StepUp.CheckAsync(user.Id, AuthHarness.SessionIdOf(session), Ct);

    private Task<TwoFactorVerified> VerifyAsync(LoginResult session, string? code, string? recoveryCode = null) =>
        _h.TwoFactor.VerifyAsync(session.UserId, session.TenantId, AuthHarness.SessionIdOf(session),
            new VerifyTwoFactorBody(code, recoveryCode), Ct);

    /// <summary>Signs in an enrolled user with the password and a code</summary>
    private async Task<LoginResult> SignInWithCodeAsync(byte[] secret, int stepOffset = 0)
    {
        var outcome = await _h.Login.Handle(new LoginRequest("admin", AuthHarness.Password), Ct);
        return await _h.TwoFactorLogin.Handle(
            new TwoFactorLoginRequest(outcome.Challenge!.Ticket, _h.CurrentCode(secret, stepOffset), null), Ct);
    }

    [Fact]
    public async Task A_user_without_2fa_signs_in_with_only_a_password_and_no_setup_step()
    {
        await _h.AddSuperAdminAsync();

        var session = await _h.SignInAsync("admin");

        var claims = new JwtSecurityTokenHandler().ReadJwtToken(session.AccessToken).Claims.Select(c => c.Type);
        Assert.DoesNotContain("mfa_setup", claims);
    }

    [Fact]
    public async Task The_first_password_change_is_still_forced()
    {
        var user = await _h.AddSuperAdminAsync();
        await _h.MakePasswordTemporaryAsync(user);

        var session = await _h.SignInAsync("admin");

        var token = new JwtSecurityTokenHandler().ReadJwtToken(session.AccessToken);
        Assert.Contains(token.Claims, c => c.Type == AuthClaims.MustChangePassword && c.Value == "true");
    }

    [Fact]
    public async Task Without_2fa_set_up_a_write_needs_setting_it_up()
    {
        var user = await _h.AddSuperAdminAsync();
        var session = await _h.SignInAsync("admin");

        Assert.Equal(StepUpOutcome.NotEnrolled, await CheckAsync(user, session));
    }

    [Fact]
    public async Task Setting_up_2fa_counts_as_a_check()
    {
        var user = await _h.AddSuperAdminAsync();
        var first = await _h.SignInAsync("admin");
        await _h.TwoFactor.BeginSetupAsync(user.Id, null, Ct);
        // What the authenticator app got from the QR code
        var secret = _h.Protector.Unprotect(user.TwoFactorPendingSecret!, user.Id);

        var enabled = await _h.TwoFactor.ConfirmSetupAsync(user.Id, null, _h.CurrentCode(secret), Ct);

        Assert.Equal(StepUpOutcome.Allowed, await CheckAsync(user, enabled.Session));
        // The session from before setup was signed out
        Assert.Equal(StepUpOutcome.VerificationNeeded, await CheckAsync(user, first));
    }

    [Fact]
    public async Task The_code_typed_at_sign_in_counts_as_a_check()
    {
        var user = await _h.AddSuperAdminAsync();
        var secret = await _h.EnableTwoFactorAsync(user);

        var session = await SignInWithCodeAsync(secret);

        Assert.Equal(StepUpOutcome.Allowed, await CheckAsync(user, session));
    }

    [Fact]
    public async Task A_check_lasts_for_the_window_then_is_needed_again()
    {
        var user = await _h.AddSuperAdminAsync();
        var session = await SignInWithCodeAsync(await _h.EnableTwoFactorAsync(user));

        _h.Clock.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1));
        Assert.Equal(StepUpOutcome.Allowed, await CheckAsync(user, session));

        _h.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(StepUpOutcome.VerificationNeeded, await CheckAsync(user, session));
    }

    [Fact]
    public async Task The_window_comes_from_the_settings()
    {
        _h.TwoFactorSettings.StepUpMinutes = 1;
        var user = await _h.AddSuperAdminAsync();
        var session = await SignInWithCodeAsync(await _h.EnableTwoFactorAsync(user));

        _h.Clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(StepUpOutcome.VerificationNeeded, await CheckAsync(user, session));
    }

    [Fact]
    public async Task Verifying_a_code_allows_writes_again_for_the_window()
    {
        var user = await _h.AddSuperAdminAsync();
        var secret = await _h.EnableTwoFactorAsync(user);
        var session = await SignInWithCodeAsync(secret, stepOffset: -1);
        _h.Clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(StepUpOutcome.VerificationNeeded, await CheckAsync(user, session));

        var verified = await VerifyAsync(session, _h.CurrentCode(secret));

        Assert.Equal(_h.Clock.GetUtcNow().UtcDateTime.AddMinutes(10), verified.VerifiedUntil);
        Assert.Equal(StepUpOutcome.Allowed, await CheckAsync(user, session));
        Assert.Contains(await _h.Db.AuditLogs.Select(a => a.Action).ToListAsync(Ct), a => a == "user.2fa_verified");
    }

    [Fact]
    public async Task A_recovery_code_verifies_too_and_is_used_up()
    {
        var user = await _h.AddSuperAdminAsync();
        var secret = await _h.EnableTwoFactorAsync(user);
        var codes = await _h.AddRecoveryCodesAsync(user);
        var session = await SignInWithCodeAsync(secret);
        _h.Clock.Advance(TimeSpan.FromMinutes(11));

        await VerifyAsync(session, code: null, recoveryCode: codes[0]);

        Assert.Equal(StepUpOutcome.Allowed, await CheckAsync(user, session));
        await Assert.ThrowsAsync<FieldErrorsException>(() => VerifyAsync(session, code: null, recoveryCode: codes[0]));
    }

    [Fact]
    public async Task A_code_used_at_sign_in_cant_be_used_again_to_verify()
    {
        var user = await _h.AddSuperAdminAsync();
        var secret = await _h.EnableTwoFactorAsync(user);
        var session = await SignInWithCodeAsync(secret);

        var ex = await Assert.ThrowsAsync<FieldErrorsException>(() => VerifyAsync(session, _h.CurrentCode(secret)));

        Assert.True(ex.FieldErrors.ContainsKey("code"));
    }

    [Fact]
    public async Task Refreshing_the_session_keeps_the_check_and_its_time()
    {
        var user = await _h.AddSuperAdminAsync();
        var session = await SignInWithCodeAsync(await _h.EnableTwoFactorAsync(user));
        _h.Clock.Advance(TimeSpan.FromMinutes(5));

        var refreshed = await _h.Refresh.Handle(new RefreshTokenRequest(session.RefreshToken), Ct);

        Assert.Equal(StepUpOutcome.Allowed, await CheckAsync(user, refreshed));
        _h.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(StepUpOutcome.VerificationNeeded, await CheckAsync(user, refreshed));
    }

    [Fact]
    public async Task Another_tab_still_holding_an_older_token_of_the_same_sign_in_shares_the_check()
    {
        var user = await _h.AddSuperAdminAsync();
        var secret = await _h.EnableTwoFactorAsync(user);
        var secondTab = await SignInWithCodeAsync(secret, stepOffset: -1);
        // The first tab refreshes: the token the second tab holds now belongs to an older link of the chain
        var firstTab = await _h.Refresh.Handle(new RefreshTokenRequest(secondTab.RefreshToken), Ct);
        Assert.Equal(StepUpOutcome.Allowed, await CheckAsync(user, secondTab));

        _h.Clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(StepUpOutcome.VerificationNeeded, await CheckAsync(user, secondTab));
        await VerifyAsync(firstTab, _h.CurrentCode(secret));

        Assert.Equal(StepUpOutcome.Allowed, await CheckAsync(user, secondTab));
        Assert.Equal(StepUpOutcome.Allowed, await CheckAsync(user, firstTab));
    }

    [Fact]
    public async Task A_check_in_one_sign_in_doesnt_count_for_another()
    {
        var user = await _h.AddSuperAdminAsync();
        var secret = await _h.EnableTwoFactorAsync(user);
        var laptop = await SignInWithCodeAsync(secret, stepOffset: -1);
        _h.Clock.Advance(TimeSpan.FromMinutes(11));
        // A second device signs in with a recovery code... then the laptop verifies
        var phone = await _h.TwoFactorLogin.Handle(new TwoFactorLoginRequest(
            (await _h.Login.Handle(new LoginRequest("admin", AuthHarness.Password), Ct)).Challenge!.Ticket,
            null, (await _h.AddRecoveryCodesAsync(user))[0]), Ct);
        _h.Clock.Advance(TimeSpan.FromMinutes(11));

        await VerifyAsync(laptop, _h.CurrentCode(secret));

        Assert.Equal(StepUpOutcome.Allowed, await CheckAsync(user, laptop));
        Assert.Equal(StepUpOutcome.VerificationNeeded, await CheckAsync(user, phone));
    }

    [Fact]
    public async Task A_signed_out_session_doesnt_count()
    {
        var user = await _h.AddSuperAdminAsync();
        var session = await SignInWithCodeAsync(await _h.EnableTwoFactorAsync(user));

        await _h.Logout.Handle(new LogoutRequest(session.RefreshToken), Ct);

        Assert.Equal(StepUpOutcome.VerificationNeeded, await CheckAsync(user, session));
    }

    [Fact]
    public async Task Another_users_session_doesnt_count()
    {
        var admin = await _h.AddSuperAdminAsync();
        var adminSession = await SignInWithCodeAsync(await _h.EnableTwoFactorAsync(admin));
        var other = await _h.AddSuperAdminAsync("other", "other@fintara.test");
        await _h.EnableTwoFactorAsync(other);

        Assert.Equal(StepUpOutcome.VerificationNeeded, await _h.StepUp.CheckAsync(other.Id, AuthHarness.SessionIdOf(adminSession), Ct));
    }

    [Fact]
    public async Task Demo_accounts_make_changes_without_2fa()
    {
        var demo = await _h.AddSuperAdminAsync("demo-merchant", "demo@fintara.test");

        var session = await _h.SignInAsync("demo-merchant");

        Assert.Equal(StepUpOutcome.Allowed, await CheckAsync(demo, session));
    }

    [Fact]
    public async Task Verifying_without_2fa_set_up_is_refused()
    {
        await _h.AddSuperAdminAsync();
        var session = await _h.SignInAsync("admin");

        await Assert.ThrowsAsync<ConflictException>(() => VerifyAsync(session, "123456"));
    }

    [Fact]
    public async Task A_wrong_code_is_a_field_error()
    {
        var user = await _h.AddSuperAdminAsync();
        var secret = await _h.EnableTwoFactorAsync(user);
        var session = await SignInWithCodeAsync(secret);

        var ex = await Assert.ThrowsAsync<FieldErrorsException>(() => VerifyAsync(session, WrongCode(secret)));

        Assert.Equal(TwoFactorLoginHandler.WrongCodeMessage, ex.FieldErrors["code"]);
    }

    [Fact]
    public async Task Five_wrong_codes_lock_the_account_and_sign_it_out_everywhere()
    {
        var user = await _h.AddSuperAdminAsync();
        var secret = await _h.EnableTwoFactorAsync(user);
        var session = await SignInWithCodeAsync(secret);

        for (var i = 0; i < User.MaxFailedLoginAttempts - 1; i++)
        {
            await Assert.ThrowsAsync<FieldErrorsException>(() => VerifyAsync(session, WrongCode(secret)));
        }
        var last = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => VerifyAsync(session, WrongCode(secret)));

        Assert.Equal(TwoFactorService.SignedOutMessage, last.Message);
        Assert.All(await _h.Db.RefreshTokens.ToListAsync(Ct), t => Assert.True(t.IsRevoked));
        _h.Db.ChangeTracker.Clear();
        Assert.True((await _h.Db.Users.SingleAsync(u => u.Id == user.Id, Ct)).IsLockedAt(_h.Clock.GetUtcNow().UtcDateTime));
        // Even the right code is refused now
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => VerifyAsync(session, _h.CurrentCode(secret, 1)));
    }

    /// <summary>A 6-digit code that isn't valid in any accepted window</summary>
    private string WrongCode(byte[] secret)
    {
        var valid = Enumerable.Range(-1, 3).Select(o => _h.CurrentCode(secret, o)).ToHashSet();
        return Enumerable.Range(0, 1000).Select(i => i.ToString("D6")).First(c => !valid.Contains(c));
    }
}
