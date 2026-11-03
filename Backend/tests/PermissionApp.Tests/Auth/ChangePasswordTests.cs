using System.IdentityModel.Tokens.Jwt;
using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Auth;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Tests.Auth;

public sealed class ChangePasswordTests : IDisposable
{
    private const string NewPassword = "Brand-new-Pass1!";

    private readonly AuthHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<LoginResult> SignIn(string password = AuthHarness.Password) =>
        _h.Login.Handle(new LoginRequest("admin", password), Ct);

    private Task<LoginResult> Change(User user, string current, string next = NewPassword) =>
        _h.ChangePassword.Handle(new ChangePasswordRequest(user.Id, null, current, next), Ct);

    private async Task<User> Reload(User user)
    {
        _h.Db.ChangeTracker.Clear();
        return await _h.Db.Users.SingleAsync(u => u.Id == user.Id, Ct);
    }

    private static bool HasMustChangeClaim(string accessToken) =>
        new JwtSecurityTokenHandler().ReadJwtToken(accessToken).Claims
            .Any(c => c.Type == AuthClaims.MustChangePassword && c.Value == "true");

    [Fact]
    public async Task New_password_works_and_the_old_one_stops_working()
    {
        var user = await _h.AddSuperAdminAsync();

        await Change(user, AuthHarness.Password);

        await SignIn(NewPassword);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => SignIn());
    }

    [Fact]
    public async Task Other_devices_are_signed_out_and_this_one_gets_a_working_session()
    {
        var user = await _h.AddSuperAdminAsync();
        var otherDevice = await SignIn();

        var result = await Change(user, AuthHarness.Password);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _h.Refresh.Handle(new RefreshTokenRequest(otherDevice.RefreshToken), Ct));
        await _h.Refresh.Handle(new RefreshTokenRequest(result.RefreshToken), Ct);
    }

    [Fact]
    public async Task Temporary_password_is_flagged_until_the_user_chooses_their_own()
    {
        var user = await _h.AddSuperAdminAsync();
        await _h.MakePasswordTemporaryAsync(user);

        var signIn = await SignIn();
        Assert.True(HasMustChangeClaim(signIn.AccessToken));

        var result = await Change(user, AuthHarness.Password);

        Assert.False(HasMustChangeClaim(result.AccessToken));
        Assert.False((await Reload(user)).MustChangePassword);
    }

    [Fact]
    public async Task Wrong_current_password_is_a_field_error_and_counts_as_a_failed_attempt()
    {
        var user = await _h.AddSuperAdminAsync();

        var error = await Assert.ThrowsAsync<FieldErrorsException>(() => Change(user, "not-my-password"));

        Assert.True(error.FieldErrors.ContainsKey("currentPassword"));
        Assert.Equal(1, (await Reload(user)).FailedLoginAttempts);
    }

    [Fact]
    public async Task Too_many_wrong_current_passwords_sign_the_user_out_everywhere()
    {
        var user = await _h.AddSuperAdminAsync();
        var session = await SignIn();

        for (var i = 1; i < User.MaxFailedLoginAttempts; i++)
        {
            await Assert.ThrowsAsync<FieldErrorsException>(() => Change(user, "not-my-password"));
        }
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Change(user, "not-my-password"));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _h.Refresh.Handle(new RefreshTokenRequest(session.RefreshToken), Ct));
    }

    [Fact]
    public async Task New_password_must_differ_from_the_current_one()
    {
        var user = await _h.AddSuperAdminAsync();

        var error = await Assert.ThrowsAsync<FieldErrorsException>(() =>
            Change(user, AuthHarness.Password, AuthHarness.Password));

        Assert.True(error.FieldErrors.ContainsKey("newPassword"));
    }

    [Theory]
    [InlineData("Short1!", false)]
    [InlineData("alllowercase1!", false)]
    [InlineData("ALLUPPERCASE1!", false)]
    [InlineData("NoNumbersHere!", false)]
    [InlineData("NoSymbolsHere1", false)]
    [InlineData("admin-Admin-123!", true)] // containing the username is allowed
    public void Password_rules(string password, bool valid)
    {
        var result = new ChangePasswordBodyValidator().Validate(new ChangePasswordBody("current", password));
        Assert.Equal(valid, result.IsValid);
    }
}
