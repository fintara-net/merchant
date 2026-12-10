using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Common.Email;
using PermissionApp.Infrastructure.Email;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.Email;

/// <summary>Sending email: the SMTP sender against a local fake server, and the settings that pick it.</summary>
public sealed class SmtpEmailSenderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly EmailMessage Message = new("new.user@example.com", "Your sign-in", "Hello\nLine two");

    private static IEmailSender SenderFrom(Dictionary<string, string?> settings)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEmail(config);
        return services.BuildServiceProvider().GetRequiredService<IEmailSender>();
    }

    private static Dictionary<string, string?> SettingsFor(int port, string? username = null) => new()
    {
        ["Email:Smtp:Host"] = "127.0.0.1",
        ["Email:Smtp:Port"] = port.ToString(),
        ["Email:Smtp:Security"] = "None",
        ["Email:Smtp:From"] = "no-reply@onebnpl.test",
        ["Email:Smtp:Username"] = username,
        ["Email:Smtp:Password"] = username is null ? null : "smtp-secret",
    };

    [Fact]
    public async Task Without_a_host_email_is_not_configured_and_sending_says_so()
    {
        var sender = SenderFrom([]);

        Assert.False(sender.IsConfigured);
        var ex = await Assert.ThrowsAsync<EmailDeliveryException>(() => sender.SendAsync(Message, Ct));
        Assert.Equal(NotConfiguredEmailSender.Reason, ex.Message);
    }

    [Fact]
    public void A_host_without_a_from_address_is_not_configured()
    {
        Assert.False(SenderFrom(new() { ["Email:Smtp:Host"] = "smtp.example.com" }).IsConfigured);
    }

    [Fact]
    public async Task It_sends_a_plain_text_message_to_the_recipient()
    {
        await using var server = new FakeSmtpServer();
        var sender = SenderFrom(SettingsFor(server.Port));

        Assert.True(sender.IsConfigured);
        await sender.SendAsync(Message, Ct);

        var data = Assert.Single(server.Messages);
        Assert.Equal("new.user@example.com", Assert.Single(server.Recipients));
        Assert.Contains("Subject: Your sign-in", data);
        Assert.Contains("From: OneBNPL Plus <no-reply@onebnpl.test>", data);
        Assert.Contains("Content-Type: text/plain", data);
        Assert.Contains("Hello", data);
        Assert.DoesNotContain("text/html", data);
    }

    [Fact]
    public async Task It_logs_in_when_a_username_is_set()
    {
        await using var server = new FakeSmtpServer();

        await SenderFrom(SettingsFor(server.Port, username: "mailer")).SendAsync(Message, Ct);

        var login = Encoding.UTF8.GetString(Convert.FromBase64String(Assert.Single(server.Logins)));
        Assert.Equal("\0mailer\0smtp-secret", login);
    }

    [Fact]
    public async Task A_refusal_becomes_a_reason_with_only_the_status_code()
    {
        await using var server = new FakeSmtpServer { RefuseMailWith = "421 4.3.0 new.user@example.com Hello try later" };

        var ex = await Assert.ThrowsAsync<EmailDeliveryException>(
            () => SenderFrom(SettingsFor(server.Port)).SendAsync(Message, Ct));

        Assert.Equal("SMTP 421", ex.Message);
        Assert.Empty(server.Messages);
    }

    [Fact]
    public async Task Nothing_listening_is_a_connection_failure()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var closedPort = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var ex = await Assert.ThrowsAsync<EmailDeliveryException>(
            () => SenderFrom(SettingsFor(closedPort)).SendAsync(Message, Ct));

        Assert.Equal("SMTP connection failed", ex.Message);
    }

    [Theory]
    [InlineData("Auto")]
    [InlineData("StartTlsWhenAvailable")]
    [InlineData("nonsense")]
    public void Only_required_tls_or_none_is_accepted(string security)
    {
        var settings = SettingsFor(25);
        settings["Email:Smtp:Security"] = security;

        var ex = Assert.Throws<OptionsValidationException>(() => SenderFrom(settings));
        Assert.Contains("Email:Smtp:Security", ex.Message);
    }

    [Fact]
    public void An_invalid_from_address_is_refused()
    {
        var settings = SettingsFor(25);
        settings["Email:Smtp:From"] = "not an address";

        Assert.Throws<OptionsValidationException>(() => SenderFrom(settings));
    }
}
