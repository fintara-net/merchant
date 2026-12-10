using System.IdentityModel.Tokens.Jwt;
using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Organisations;
using PermissionApp.Application.Features.Users;
using PermissionApp.Application.Features.Users.Credentials;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Tests.Users;

/// <summary>
/// "Email credentials to user" on New user: the temporary password goes by email, never back to
/// the creator; a failed email leaves the user "not delivered" with a Resend.
/// </summary>
public sealed class CredentialsEmailTests : IDisposable
{
    private readonly CredentialsHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Emailing_returns_no_password_and_the_user_waits_for_the_email()
    {
        var created = await _h.CreateAsync(emailCredentials: true);

        Assert.Null(created.TemporaryPassword);
        Assert.Equal("pending", created.User.CredentialDelivery);
        Assert.Empty(_h.Email.Attempted);
        var queued = await _h.Db.OutboxMessages.SingleAsync(Ct);
        Assert.Equal(CredentialsEmailHandler.Kind, queued.Kind);
        Assert.Equal(created.User.Id, queued.SubjectId);
    }

    [Fact]
    public async Task The_emailed_password_signs_in_and_must_be_changed_first()
    {
        var created = await _h.CreateAsync(emailCredentials: true);

        await _h.DrainOutboxAsync();

        var email = Assert.Single(_h.Email.Sent);
        Assert.Equal("new.user@example.com", email.To);
        var outcome = await _h.Login.Handle(new LoginRequest("new.user", CredentialsHarness.PasswordIn(email)), Ct);
        var token = new JwtSecurityTokenHandler().ReadJwtToken(outcome.Session!.AccessToken);
        Assert.Contains(token.Claims, c => c.Type == AuthClaims.MustChangePassword && c.Value == "true");

        var user = await _h.ReloadAsync(created.User.Id);
        Assert.Equal(CredentialDelivery.Delivered, user.CredentialDelivery);
        Assert.True(user.MustChangePassword);
    }

    [Fact]
    public async Task The_email_has_the_username_the_password_the_sign_in_page_and_the_first_sign_in_rule()
    {
        await _h.CreateAsync(emailCredentials: true);
        await _h.DrainOutboxAsync();

        var email = Assert.Single(_h.Email.Sent);
        Assert.Contains("Username: new.user", email.TextBody);
        Assert.Matches(@"Temporary password: \S{16}", email.TextBody);
        Assert.Contains(CredentialsHarness.LoginUrl, email.TextBody);
        Assert.Contains("choose a new password the first time you sign in", email.TextBody);
        Assert.DoesNotContain("<", email.TextBody);
    }

    [Fact]
    public async Task Before_the_email_goes_nobody_can_sign_in_as_the_new_user()
    {
        await _h.CreateAsync(emailCredentials: true);

        // Not even with a guess at the usual temporary-password shape
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => _h.Login.Handle(new LoginRequest("new.user", "pending"), Ct));
    }

    [Fact]
    public async Task When_sending_keeps_failing_the_user_is_marked_not_delivered()
    {
        _h.Email.FailNext = int.MaxValue;
        var created = await _h.CreateAsync(emailCredentials: true);

        await _h.DrainOutboxAsync();

        Assert.Equal(_h.OutboxSettings.MaxAttempts, _h.Email.Attempted.Count);
        Assert.Empty(_h.Email.Sent);
        var user = await _h.ReloadAsync(created.User.Id);
        Assert.Equal(CredentialDelivery.NotDelivered, user.CredentialDelivery);
        var shown = await _h.ListedAsync(created.User.Id);
        Assert.Equal("not-delivered", shown.CredentialDelivery);
    }

    [Fact]
    public async Task A_failure_then_a_success_delivers_only_a_password_that_works()
    {
        _h.Email.FailNext = 2;
        await _h.CreateAsync(emailCredentials: true);

        await _h.DrainOutboxAsync();

        Assert.Equal(3, _h.Email.Attempted.Count);
        var delivered = CredentialsHarness.PasswordIn(Assert.Single(_h.Email.Sent));
        Assert.NotNull((await _h.Login.Handle(new LoginRequest("new.user", delivered), Ct)).Session);
        // A password from a failed attempt never works
        var undelivered = CredentialsHarness.PasswordIn(_h.Email.Attempted[0]);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => _h.Login.Handle(new LoginRequest("new.user", undelivered), Ct));
    }

    [Fact]
    public async Task Resend_emails_a_fresh_password_and_the_old_one_stops_working()
    {
        var created = await _h.CreateAsync(emailCredentials: true);
        await _h.DrainOutboxAsync();
        var first = CredentialsHarness.PasswordIn(_h.Email.Sent[0]);

        var resent = await _h.Users.ResendCredentialsAsync(_h.SuperAdmin.Id, created.User.Id, Ct);
        Assert.Equal("pending", resent.CredentialDelivery);
        await _h.DrainOutboxAsync();

        Assert.Equal(2, _h.Email.Sent.Count);
        var second = CredentialsHarness.PasswordIn(_h.Email.Sent[1]);
        Assert.NotEqual(first, second);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _h.Login.Handle(new LoginRequest("new.user", first), Ct));
        Assert.NotNull((await _h.Login.Handle(new LoginRequest("new.user", second), Ct)).Session);
        Assert.Contains(await _h.Db.AuditLogs.Select(a => a.Action).ToListAsync(Ct), a => a == "user.credentials_resent");
    }

    [Fact]
    public async Task Resend_after_a_failed_email_delivers()
    {
        _h.Email.FailNext = int.MaxValue;
        var created = await _h.CreateAsync(emailCredentials: true);
        await _h.DrainOutboxAsync();
        _h.Email.FailNext = 0;

        await _h.Users.ResendCredentialsAsync(_h.SuperAdmin.Id, created.User.Id, Ct);
        await _h.DrainOutboxAsync();

        Assert.Single(_h.Email.Sent);
        Assert.Equal(CredentialDelivery.Delivered, (await _h.ReloadAsync(created.User.Id)).CredentialDelivery);
    }

    [Fact]
    public async Task Resend_is_refused_while_an_email_is_on_its_way()
    {
        var created = await _h.CreateAsync(emailCredentials: true);

        await Assert.ThrowsAsync<ConflictException>(
            () => _h.Users.ResendCredentialsAsync(_h.SuperAdmin.Id, created.User.Id, Ct));
    }

    [Fact]
    public async Task Nobody_resends_their_own_credentials()
    {
        await Assert.ThrowsAsync<ForbiddenAccessException>(
            () => _h.Users.ResendCredentialsAsync(_h.SuperAdmin.Id, _h.SuperAdmin.Id, Ct));
    }

    [Fact]
    public async Task Emailing_is_refused_when_email_is_not_set_up()
    {
        _h.Email.IsConfigured = false;

        var ex = await Assert.ThrowsAsync<FieldErrorsException>(() => _h.CreateAsync(emailCredentials: true));

        Assert.True(ex.FieldErrors.ContainsKey("emailCredentials"));
        Assert.Empty(await _h.Db.Users.Where(u => u.Username == "new.user").ToListAsync(Ct));
    }

    [Fact]
    public async Task Resend_is_refused_when_email_is_not_set_up()
    {
        var created = await _h.CreateAsync(emailCredentials: false);
        _h.Email.IsConfigured = false;

        await Assert.ThrowsAsync<ConflictException>(
            () => _h.Users.ResendCredentialsAsync(_h.SuperAdmin.Id, created.User.Id, Ct));
    }

    [Fact]
    public async Task Without_emailing_the_password_is_shown_once_as_before()
    {
        var created = await _h.CreateAsync(emailCredentials: false);

        Assert.Matches(@"^\S{16}$", created.TemporaryPassword);
        Assert.Equal("not-emailed", created.User.CredentialDelivery);
        Assert.Empty(await _h.Db.OutboxMessages.ToListAsync(Ct));
        Assert.NotNull((await _h.Login.Handle(new LoginRequest("new.user", created.TemporaryPassword!), Ct)).Session);
        // Not retrievable afterwards: reading the user gives no password
        var again = await _h.ListedAsync(created.User.Id);
        Assert.DoesNotContain(created.TemporaryPassword!, System.Text.Json.JsonSerializer.Serialize(again));
    }

    [Theory]
    [InlineData("first.last@example.com", true)]
    [InlineData("someone+tag@mail.example.com.np", true)]
    [InlineData("user@gmail.com", true)]
    [InlineData("user@company.co", true)]
    [InlineData("user@localhost", false)]
    [InlineData("user@example", false)]
    [InlineData("user name@example.com", false)]
    [InlineData("\"Name\" <user@example.com>", false)]
    [InlineData("a@example.com, b@example.com", false)]
    [InlineData("@example.com", false)]
    [InlineData("user@", false)]
    [InlineData("user@@example.com", false)]
    [InlineData("user@.example.com", false)]
    [InlineData("user@example..com", false)]
    [InlineData("user@example.com.", false)]
    public void Only_a_single_plain_email_address_is_accepted(string email, bool valid)
    {
        var request = new CreateDashboardUserRequest("new.user", "New", null, "User", "9800000002", email,
            StatusValues.Active, UserTypeNames.Merchant, null, Guid.NewGuid(), DashboardRolesForTests.Viewer);

        var result = new CreateDashboardUserRequestValidator().Validate(request);

        Assert.Equal(valid, !result.Errors.Any(e => e.PropertyName == "Email"));
    }
}

internal static class DashboardRolesForTests
{
    public const string Viewer = PermissionApp.Application.Features.Authorization.DashboardRoles.MerchantViewer;
}
