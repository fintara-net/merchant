using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Features.Auth;

namespace PermissionApp.Tests.Auth;

public sealed class RefreshAndLogoutTests : IDisposable
{
    private readonly AuthHarness _h = new();

    public void Dispose() => _h.Dispose();

    private Task<LoginResult> SignIn(string login = "admin") =>
        _h.Login.Handle(new LoginRequest(login, AuthHarness.Password), TestContext.Current.CancellationToken);

    private Task<LoginResult> Refresh(string token) =>
        _h.Refresh.Handle(new RefreshTokenRequest(token), TestContext.Current.CancellationToken);

    [Fact]
    public async Task Refresh_swaps_the_token_for_a_new_one()
    {
        await _h.AddSuperAdminAsync();
        var first = await SignIn();

        var second = await Refresh(first.RefreshToken);

        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Refresh(first.RefreshToken));
    }

    [Fact]
    public async Task Unknown_token_is_rejected()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Refresh("not-a-real-token"));
    }

    [Fact]
    public async Task Reusing_an_old_token_signs_the_user_out_everywhere()
    {
        await _h.AddSuperAdminAsync();
        var stolen = await SignIn();
        var current = await Refresh(stolen.RefreshToken);
        var otherDevice = await SignIn();

        _h.Clock.Advance(TimeSpan.FromMinutes(1));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Refresh(stolen.RefreshToken));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Refresh(current.RefreshToken));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Refresh(otherDevice.RefreshToken));
    }

    [Fact]
    public async Task Reuse_right_after_a_swap_is_treated_as_two_tabs_not_theft()
    {
        await _h.AddSuperAdminAsync();
        var first = await SignIn();
        var current = await Refresh(first.RefreshToken);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Refresh(first.RefreshToken));

        var next = await Refresh(current.RefreshToken);
        Assert.False(string.IsNullOrEmpty(next.AccessToken));
    }

    [Fact]
    public async Task Suspending_a_user_ends_their_sessions_at_the_next_refresh()
    {
        var user = await _h.AddSuperAdminAsync();
        var session = await SignIn();

        user.Suspend();
        await _h.Db.SaveChangesAsync(TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Refresh(session.RefreshToken));
    }

    [Fact]
    public async Task Suspending_an_organisation_ends_its_users_sessions_at_the_next_refresh()
    {
        var (_, tenant, _) = await _h.AddTenantUserAsync();
        var session = await SignIn("ops@nabil.test");

        tenant.Suspend();
        await _h.Db.SaveChangesAsync(TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Refresh(session.RefreshToken));
    }

    [Fact]
    public async Task A_lockout_does_not_end_an_existing_session()
    {
        // Otherwise anyone could sign a user out just by typing wrong passwords for them.
        await _h.AddSuperAdminAsync();
        var session = await SignIn();
        for (var i = 0; i < 5; i++)
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                _h.Login.Handle(new LoginRequest("admin", "wrong"), TestContext.Current.CancellationToken));
        }

        var refreshed = await Refresh(session.RefreshToken);
        Assert.False(string.IsNullOrEmpty(refreshed.AccessToken));
    }

    [Fact]
    public async Task Logout_ends_the_session()
    {
        await _h.AddSuperAdminAsync();
        var session = await SignIn();

        await _h.Logout.Handle(new LogoutRequest(session.RefreshToken), TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Refresh(session.RefreshToken));
        Assert.True((await _h.Db.RefreshTokens.SingleAsync(TestContext.Current.CancellationToken)).IsRevoked);
    }

    [Fact]
    public async Task Logout_with_an_unknown_or_used_token_does_not_fail()
    {
        await _h.AddSuperAdminAsync();
        var session = await SignIn();
        await _h.Logout.Handle(new LogoutRequest(session.RefreshToken), TestContext.Current.CancellationToken);

        await _h.Logout.Handle(new LogoutRequest(session.RefreshToken), TestContext.Current.CancellationToken);
        await _h.Logout.Handle(new LogoutRequest("not-a-real-token"), TestContext.Current.CancellationToken);
    }
}
