using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Tests.Authentication;

public sealed class TwoFactorLoginTests : IDisposable
{
    private readonly AuthHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(User User, byte[] Secret)> AdminWithTwoFactorAsync()
    {
        var user = await _h.AddSuperAdminAsync();
        return (user, await _h.EnableTwoFactorAsync(user));
    }

    private async Task<string> PasswordStepAsync(string password = AuthHarness.Password)
    {
        var outcome = await _h.Login.Handle(new LoginRequest("admin", password), Ct);
        Assert.Null(outcome.Session);
        return outcome.Challenge!.Ticket;
    }

    private Task<LoginResult> CodeStep(string ticket, string? code, string? recoveryCode = null) =>
        _h.TwoFactorLogin.Handle(new TwoFactorLoginRequest(ticket, code, recoveryCode), Ct);

    private async Task AssertWrongCode(string ticket, string code)
    {
        var ex = await Assert.ThrowsAsync<FieldErrorsException>(() => CodeStep(ticket, code));
        Assert.Equal(TwoFactorLoginHandler.WrongCodeMessage, ex.FieldErrors["code"]);
    }

    [Fact]
    public async Task The_password_alone_gives_a_ticket_but_no_session()
    {
        await AdminWithTwoFactorAsync();

        var outcome = await _h.Login.Handle(new LoginRequest("admin", AuthHarness.Password), Ct);

        Assert.Null(outcome.Session);
        Assert.NotNull(outcome.Challenge);
        Assert.Equal(_h.Clock.GetUtcNow().UtcDateTime.Add(LoginHandler.TwoFactorTicketLifetime), outcome.Challenge.ExpiresAt);
        Assert.Empty(await _h.Db.RefreshTokens.ToListAsync(Ct));
    }

    [Fact]
    public async Task The_right_code_signs_in()
    {
        var (_, secret) = await AdminWithTwoFactorAsync();
        var ticket = await PasswordStepAsync();

        var session = await CodeStep(ticket, _h.CurrentCode(secret));

        Assert.False(string.IsNullOrEmpty(session.AccessToken));
        Assert.Single(await _h.Db.RefreshTokens.ToListAsync(Ct));
    }

    [Fact]
    public async Task The_code_from_the_previous_window_still_works()
    {
        var (_, secret) = await AdminWithTwoFactorAsync();
        var ticket = await PasswordStepAsync();

        await CodeStep(ticket, _h.CurrentCode(secret, stepOffset: -1));
    }

    [Fact]
    public async Task A_code_works_only_once()
    {
        var (_, secret) = await AdminWithTwoFactorAsync();
        var code = _h.CurrentCode(secret);
        await CodeStep(await PasswordStepAsync(), code);

        await AssertWrongCode(await PasswordStepAsync(), code);
    }

    [Fact]
    public async Task Five_wrong_codes_lock_the_account()
    {
        var (_, secret) = await AdminWithTwoFactorAsync();
        var ticket = await PasswordStepAsync();
        for (var i = 0; i < 4; i++)
        {
            await AssertWrongCode(ticket, "000000");
        }

        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CodeStep(ticket, "000000"));
        Assert.Equal(TwoFactorLoginHandler.TooManyAttemptsMessage, ex.Message);

        // Even the right code and the right password are refused now
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CodeStep(ticket, _h.CurrentCode(secret)));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => PasswordStepAsync());
    }

    [Fact]
    public async Task Signing_in_with_the_password_again_does_not_reset_the_wrong_code_count()
    {
        await AdminWithTwoFactorAsync();
        var ticket = await PasswordStepAsync();
        for (var i = 0; i < 4; i++)
        {
            await AssertWrongCode(ticket, "000000");
        }

        var fresh = await PasswordStepAsync();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CodeStep(fresh, "000000"));
    }

    [Fact]
    public async Task A_ticket_expires_after_five_minutes()
    {
        var (_, secret) = await AdminWithTwoFactorAsync();
        var ticket = await PasswordStepAsync();

        _h.Clock.Advance(LoginHandler.TwoFactorTicketLifetime + TimeSpan.FromSeconds(1));

        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CodeStep(ticket, _h.CurrentCode(secret)));
        Assert.Equal(TwoFactorLoginHandler.TicketExpiredMessage, ex.Message);
    }

    [Fact]
    public async Task An_access_token_or_made_up_ticket_is_not_accepted()
    {
        var user = await _h.AddSuperAdminAsync();
        var accessToken = (await _h.SignInAsync("admin")).AccessToken;
        var secret = await _h.EnableTwoFactorAsync(user);

        foreach (var fake in new[] { accessToken, "not-a-ticket", "" })
        {
            var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CodeStep(fake, _h.CurrentCode(secret)));
            Assert.Equal(TwoFactorLoginHandler.TicketExpiredMessage, ex.Message);
        }
    }

    [Fact]
    public async Task A_recovery_code_signs_in_once()
    {
        var (user, _) = await AdminWithTwoFactorAsync();
        var codes = await _h.AddRecoveryCodesAsync(user);

        await CodeStep(await PasswordStepAsync(), code: null, recoveryCode: codes[0].ToLowerInvariant());

        var ticket = await PasswordStepAsync();
        var ex = await Assert.ThrowsAsync<FieldErrorsException>(
            () => CodeStep(ticket, code: null, recoveryCode: codes[0]));
        Assert.Equal(TwoFactorLoginHandler.WrongRecoveryCodeMessage, ex.FieldErrors["recoveryCode"]);

        var audit = await _h.Db.AuditLogs.SingleAsync(a => a.Action == "user.2fa_recovery_code_used", Ct);
        Assert.Contains("\"recoveryCodesLeft\":9", audit.Details);
    }

    [Fact]
    public async Task A_ticket_from_before_an_admin_reset_no_longer_works()
    {
        var (user, secret) = await AdminWithTwoFactorAsync();
        var ticket = await PasswordStepAsync();

        user.ResetTwoFactor();
        await _h.Db.SaveChangesAsync(Ct);

        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CodeStep(ticket, _h.CurrentCode(secret)));
        Assert.Equal(TwoFactorLoginHandler.TicketExpiredMessage, ex.Message);
    }

    [Fact]
    public void Validator_needs_exactly_one_kind_of_code()
    {
        var validator = new TwoFactorLoginRequestValidator();
        Assert.False(validator.Validate(new TwoFactorLoginRequest("t", null, null)).IsValid);
        Assert.False(validator.Validate(new TwoFactorLoginRequest("t", "123456", "ABCDE-FGHJK")).IsValid);
        Assert.True(validator.Validate(new TwoFactorLoginRequest("t", "123456", null)).IsValid);
        Assert.True(validator.Validate(new TwoFactorLoginRequest("t", null, "ABCDE-FGHJK")).IsValid);
    }
}
