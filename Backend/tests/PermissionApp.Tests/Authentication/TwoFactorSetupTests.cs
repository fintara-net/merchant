using System.IdentityModel.Tokens.Jwt;
using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Tests.Authentication;

public sealed class TwoFactorSetupTests : IDisposable
{
    private readonly AuthHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static bool HasClaim(string accessToken, string type) =>
        new JwtSecurityTokenHandler().ReadJwtToken(accessToken).Claims.Any(c => c.Type == type && c.Value == "true");

    private static byte[] SecretFrom(TwoFactorSetupResponse setup)
    {
        // Decode base32 the way an authenticator app would
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = string.Concat(setup.Secret.Select(c => Convert.ToString(alphabet.IndexOf(c), 2).PadLeft(5, '0')));
        return Enumerable.Range(0, bits.Length / 8).Select(i => Convert.ToByte(bits.Substring(i * 8, 8), 2)).ToArray();
    }

    private async Task<User> Reload(User user)
    {
        _h.Db.ChangeTracker.Clear();
        return await _h.Db.Users.SingleAsync(u => u.Id == user.Id, Ct);
    }

    private async Task<(User User, TwoFactorEnabledResult Result, byte[] Secret)> SetUpAsync()
    {
        var user = await _h.AddSuperAdminAsync();
        var setup = await _h.TwoFactor.BeginSetupAsync(user.Id, null, Ct);
        var secret = SecretFrom(setup);
        var result = await _h.TwoFactor.ConfirmSetupAsync(user.Id, null, _h.CurrentCode(secret), Ct);
        return (user, result, secret);
    }

    [Fact]
    public async Task Without_2FA_the_session_is_limited_to_setting_it_up()
    {
        await _h.AddSuperAdminAsync();

        var session = await _h.SignInAsync("admin");

        Assert.True(HasClaim(session.AccessToken, AuthClaims.TwoFactorSetupRequired));
    }

    [Fact]
    public async Task A_demo_account_signs_in_without_setting_up_2FA()
    {
        var demo = await _h.AddSuperAdminAsync("demo-merchant", "demo@fintara.test");
        var other = await _h.AddSuperAdminAsync("someone", "someone@fintara.test");

        var demoSession = await _h.SignInAsync("demo-merchant");
        var otherSession = await _h.SignInAsync("someone");

        Assert.False(HasClaim(demoSession.AccessToken, AuthClaims.TwoFactorSetupRequired));
        Assert.True(HasClaim(otherSession.AccessToken, AuthClaims.TwoFactorSetupRequired));
        Assert.True(_h.Demo.IsDemo(demo));
        Assert.False(_h.Demo.RequiresTwoFactor(demo));
        Assert.True(_h.Demo.RequiresTwoFactor(other));
    }

    [Fact]
    public async Task With_no_demo_accounts_set_everyone_needs_2FA()
    {
        var user = await _h.AddSuperAdminAsync("demo-merchant", "demo@fintara.test");
        var none = new DemoAccounts(Microsoft.Extensions.Options.Options.Create(new DemoAccountSettings()));

        Assert.True(none.RequiresTwoFactor(user));
        Assert.False(none.IsDemo(user));
    }

    [Fact]
    public async Task Setup_gives_a_QR_link_and_changes_nothing_until_confirmed()
    {
        var user = await _h.AddSuperAdminAsync();

        var setup = await _h.TwoFactor.BeginSetupAsync(user.Id, null, Ct);

        Assert.Equal(32, setup.Secret.Length);
        Assert.StartsWith("otpauth://totp/Fintara:admin?secret=" + setup.Secret, setup.OtpAuthUri);
        var stored = await Reload(user);
        Assert.False(stored.TwoFactorEnabled);
        Assert.NotNull(stored.TwoFactorPendingSecret);
        Assert.DoesNotContain(setup.Secret, stored.TwoFactorPendingSecret);
        Assert.NotNull((await _h.Login.Handle(new LoginRequest("admin", AuthHarness.Password), Ct)).Session);
    }

    [Fact]
    public async Task A_wrong_code_does_not_turn_it_on()
    {
        var user = await _h.AddSuperAdminAsync();
        await _h.TwoFactor.BeginSetupAsync(user.Id, null, Ct);

        var ex = await Assert.ThrowsAsync<FieldErrorsException>(
            () => _h.TwoFactor.ConfirmSetupAsync(user.Id, null, "000000", Ct));

        Assert.Equal(TwoFactorService.WrongSetupCodeMessage, ex.FieldErrors["code"]);
        Assert.False((await Reload(user)).TwoFactorEnabled);
    }

    [Fact]
    public async Task Starting_again_replaces_the_unconfirmed_secret()
    {
        var user = await _h.AddSuperAdminAsync();
        var first = SecretFrom(await _h.TwoFactor.BeginSetupAsync(user.Id, null, Ct));
        await _h.TwoFactor.BeginSetupAsync(user.Id, null, Ct);

        await Assert.ThrowsAsync<FieldErrorsException>(
            () => _h.TwoFactor.ConfirmSetupAsync(user.Id, null, _h.CurrentCode(first), Ct));
    }

    [Fact]
    public async Task Confirming_turns_it_on_signs_out_other_devices_and_returns_recovery_codes()
    {
        var user = await _h.AddSuperAdminAsync();
        var otherDevice = await _h.SignInAsync("admin");
        var secret = SecretFrom(await _h.TwoFactor.BeginSetupAsync(user.Id, null, Ct));

        var result = await _h.TwoFactor.ConfirmSetupAsync(user.Id, null, _h.CurrentCode(secret), Ct);

        Assert.True((await Reload(user)).TwoFactorEnabled);
        Assert.Equal(RecoveryCodes.Count, result.RecoveryCodes.Count);
        Assert.False(HasClaim(result.Session.AccessToken, AuthClaims.TwoFactorSetupRequired));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _h.Refresh.Handle(new RefreshTokenRequest(otherDevice.RefreshToken), Ct));
        await _h.Refresh.Handle(new RefreshTokenRequest(result.Session.RefreshToken), Ct);

        Assert.True(await _h.Db.AuditLogs.AnyAsync(a => a.Action == "user.2fa_enabled", Ct));
        Assert.Equal(RecoveryCodes.Count, (await _h.TwoFactor.GetStatusAsync(user.Id, Ct)).RecoveryCodesLeft);
    }

    [Fact]
    public async Task Once_on_sign_in_asks_for_a_code_and_the_setup_code_cannot_be_reused()
    {
        var (_, _, secret) = await SetUpAsync();

        var outcome = await _h.Login.Handle(new LoginRequest("admin", AuthHarness.Password), Ct);
        Assert.Null(outcome.Session);

        await Assert.ThrowsAsync<FieldErrorsException>(() => _h.TwoFactorLogin.Handle(
            new TwoFactorLoginRequest(outcome.Challenge!.Ticket, _h.CurrentCode(secret), null), Ct));
    }

    [Fact]
    public async Task Setup_cannot_be_started_again_while_on()
    {
        var (user, _, _) = await SetUpAsync();

        await Assert.ThrowsAsync<ConflictException>(() => _h.TwoFactor.BeginSetupAsync(user.Id, null, Ct));
    }

    [Fact]
    public async Task New_recovery_codes_need_the_password_and_a_code_and_replace_the_old_ones()
    {
        var (user, enabled, secret) = await SetUpAsync();
        _h.Clock.Advance(TimeSpan.FromSeconds(30));

        var wrongPassword = await Assert.ThrowsAsync<FieldErrorsException>(() => _h.TwoFactor.RegenerateRecoveryCodesAsync(
            user.Id, null, new RegenerateRecoveryCodesBody("wrong", _h.CurrentCode(secret)), Ct));
        Assert.True(wrongPassword.FieldErrors.ContainsKey("password"));

        var wrongCode = await Assert.ThrowsAsync<FieldErrorsException>(() => _h.TwoFactor.RegenerateRecoveryCodesAsync(
            user.Id, null, new RegenerateRecoveryCodesBody(AuthHarness.Password, "000000"), Ct));
        Assert.True(wrongCode.FieldErrors.ContainsKey("code"));

        var codes = await _h.TwoFactor.RegenerateRecoveryCodesAsync(
            user.Id, null, new RegenerateRecoveryCodesBody(AuthHarness.Password, _h.CurrentCode(secret)), Ct);

        Assert.Equal(RecoveryCodes.Count, codes.Count);
        Assert.Empty(codes.Intersect(enabled.RecoveryCodes));
        var ticket = (await _h.Login.Handle(new LoginRequest("admin", AuthHarness.Password), Ct)).Challenge!.Ticket;
        await Assert.ThrowsAsync<FieldErrorsException>(() => _h.TwoFactorLogin.Handle(
            new TwoFactorLoginRequest(ticket, null, enabled.RecoveryCodes[0]), Ct));
        await _h.TwoFactorLogin.Handle(new TwoFactorLoginRequest(ticket, null, codes[0]), Ct);
    }

    [Fact]
    public async Task Too_many_wrong_attempts_at_new_recovery_codes_sign_out_everywhere()
    {
        var (user, enabled, _) = await SetUpAsync();

        for (var i = 0; i < 4; i++)
        {
            await Assert.ThrowsAsync<FieldErrorsException>(() => _h.TwoFactor.RegenerateRecoveryCodesAsync(
                user.Id, null, new RegenerateRecoveryCodesBody("wrong", "000000"), Ct));
        }
        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _h.TwoFactor.RegenerateRecoveryCodesAsync(
            user.Id, null, new RegenerateRecoveryCodesBody("wrong", "000000"), Ct));

        Assert.Equal(TwoFactorService.SignedOutMessage, ex.Message);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _h.Refresh.Handle(new RefreshTokenRequest(enabled.Session.RefreshToken), Ct));
    }
}
