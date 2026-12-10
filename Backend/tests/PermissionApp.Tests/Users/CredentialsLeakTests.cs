using System.Text.Json;
using Microsoft.Extensions.Logging;
using PermissionApp.Application.Features.Users;

namespace PermissionApp.Tests.Users;

/// <summary>
/// Required check: a generated temporary password is never kept or shown anywhere it shouldn't be.
/// It looks through the API response, every value in every database table (users, audit log,
/// outbox, …) and every log line.
/// </summary>
public sealed class CredentialsLeakTests : IDisposable
{
    private readonly CredentialsHarness _h = new();

    public void Dispose() => _h.Dispose();

    /// <summary>The response exactly as the API sends it</summary>
    private static string AsApiJson(CreatedDashboardUserResponse response) =>
        JsonSerializer.Serialize(response, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private async Task AssertNowhereAsync(string password, string? responseJson)
    {
        if (responseJson is not null) Assert.DoesNotContain(password, responseJson);
        Assert.DoesNotContain(password, await _h.WholeDatabaseAsTextAsync());
        Assert.NotEmpty(_h.Logs.Lines);
        Assert.All(_h.Logs.Lines, line => Assert.DoesNotContain(password, line));
    }

    [Fact]
    public async Task An_emailed_password_is_only_in_the_email()
    {
        var created = await _h.CreateAsync(emailCredentials: true);
        var response = AsApiJson(created);
        Assert.Contains("\"temporaryPassword\":null", response);

        await _h.DrainOutboxAsync();

        var password = CredentialsHarness.PasswordIn(Assert.Single(_h.Email.Sent));
        await AssertNowhereAsync(password, response);
    }

    [Fact]
    public async Task Passwords_of_failed_emails_are_kept_nowhere_either()
    {
        _h.Email.FailNext = 2;
        var response = AsApiJson(await _h.CreateAsync(emailCredentials: true));

        await _h.DrainOutboxAsync();

        Assert.Equal(3, _h.Email.Attempted.Count);
        foreach (var attempt in _h.Email.Attempted)
        {
            await AssertNowhereAsync(CredentialsHarness.PasswordIn(attempt), response);
        }
    }

    [Fact]
    public async Task A_resent_password_is_only_in_the_email()
    {
        var created = await _h.CreateAsync(emailCredentials: true);
        await _h.DrainOutboxAsync();
        var resent = JsonSerializer.Serialize(
            await _h.Users.ResendCredentialsAsync(_h.SuperAdmin.Id, created.User.Id, TestContext.Current.CancellationToken),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        await _h.DrainOutboxAsync();

        await AssertNowhereAsync(CredentialsHarness.PasswordIn(_h.Email.Sent[1]), resent);
    }

    [Fact]
    public async Task A_shown_password_is_only_in_the_response()
    {
        var created = await _h.CreateAsync(emailCredentials: false);
        var password = created.TemporaryPassword!;
        Assert.Contains(password, AsApiJson(created));

        // Something in the logs to check against: the worker runs (with nothing to do)
        await _h.RunWorkerAsync();
        _h.Logs.Factory().CreateLogger("test").LogInformation("worker ran");

        await AssertNowhereAsync(password, responseJson: null);
        Assert.Empty(_h.Email.Attempted);
    }
}
