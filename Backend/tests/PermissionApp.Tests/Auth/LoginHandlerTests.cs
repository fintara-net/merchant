using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Features.Auth;

namespace PermissionApp.Tests.Auth;

public sealed class LoginHandlerTests : IDisposable
{
    private readonly AuthHarness _h = new();

    public void Dispose() => _h.Dispose();

    private Task<LoginResult> LoginAs(string login, string password = AuthHarness.Password) =>
        _h.Login.Handle(new LoginRequest(login, password), TestContext.Current.CancellationToken);

    private async Task AssertRejected(string login, string password = AuthHarness.Password)
    {
        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => LoginAs(login, password));
        Assert.Equal(LoginHandler.InvalidCredentialsMessage, ex.Message);
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("ADMIN")]
    [InlineData("admin@fintara.test")]
    [InlineData("  Admin@Fintara.Test ")]
    public async Task Signs_in_with_email_or_username_ignoring_case(string login)
    {
        await _h.AddSuperAdminAsync();

        var result = await LoginAs(login);

        Assert.False(string.IsNullOrEmpty(result.AccessToken));
        Assert.False(string.IsNullOrEmpty(result.RefreshToken));
    }

    [Fact]
    public async Task Stores_only_a_hash_of_the_refresh_token()
    {
        await _h.AddSuperAdminAsync();

        var result = await LoginAs("admin");

        var stored = await _h.Db.RefreshTokens.SingleAsync(TestContext.Current.CancellationToken);
        Assert.NotEqual(result.RefreshToken, stored.TokenHash);
        Assert.Equal(RefreshTokens.Hash(result.RefreshToken), stored.TokenHash);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_user_get_the_same_message()
    {
        await _h.AddSuperAdminAsync();

        await AssertRejected("admin", "wrong-password");
        await AssertRejected("nobody@fintara.test");
    }

    [Fact]
    public async Task Locks_after_five_wrong_passwords_even_with_the_right_one()
    {
        await _h.AddSuperAdminAsync();
        for (var i = 0; i < 5; i++)
        {
            await AssertRejected("admin", "wrong-password");
        }

        await AssertRejected("admin");
    }

    [Fact]
    public async Task Lock_ends_by_itself_after_fifteen_minutes()
    {
        await _h.AddSuperAdminAsync();
        for (var i = 0; i < 5; i++)
        {
            await AssertRejected("admin", "wrong-password");
        }

        _h.Clock.Advance(TimeSpan.FromMinutes(15));

        var result = await LoginAs("admin");
        Assert.False(string.IsNullOrEmpty(result.AccessToken));
    }

    [Fact]
    public async Task Suspended_user_cannot_sign_in()
    {
        var user = await _h.AddSuperAdminAsync();
        user.Suspend();
        await _h.Db.SaveChangesAsync(TestContext.Current.CancellationToken);

        await AssertRejected("admin");
    }

    [Fact]
    public async Task Deactivated_user_cannot_sign_in()
    {
        var user = await _h.AddSuperAdminAsync();
        user.Deactivate();
        await _h.Db.SaveChangesAsync(TestContext.Current.CancellationToken);

        await AssertRejected("admin");
    }

    [Fact]
    public async Task User_of_an_active_organisation_can_sign_in()
    {
        await _h.AddTenantUserAsync();

        var result = await LoginAs("ops@nabil.test");

        Assert.NotNull(result.TenantId);
    }

    [Fact]
    public async Task User_of_a_suspended_organisation_cannot_sign_in()
    {
        var (_, tenant, _) = await _h.AddTenantUserAsync();
        tenant.Suspend();
        await _h.Db.SaveChangesAsync(TestContext.Current.CancellationToken);

        await AssertRejected("ops@nabil.test");
    }

    [Fact]
    public async Task User_removed_from_the_organisation_cannot_sign_in()
    {
        var (_, _, membership) = await _h.AddTenantUserAsync();
        membership.Deactivate();
        await _h.Db.SaveChangesAsync(TestContext.Current.CancellationToken);

        await AssertRejected("ops@nabil.test");
    }
}
