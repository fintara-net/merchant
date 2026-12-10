using System.Net.Sockets;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using PermissionApp.Application.Common.Email;

namespace PermissionApp.Infrastructure.Email;

/// <summary>
/// Sends through an SMTP server (MailKit). Failures become <see cref="EmailDeliveryException"/>
/// with the status code only: neither the message nor the server's reply text is logged or kept.
/// </summary>
public sealed class SmtpEmailSender : IEmailSender
{
    private readonly SmtpOptions _options;
    private readonly string _host;
    private readonly string _from;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(IOptions<SmtpOptions> options, ILogger<SmtpEmailSender> logger)
    {
        _options = options.Value;
        // Only registered when both are set (EmailSetup)
        _host = _options.Host ?? throw new InvalidOperationException($"{SmtpOptions.SectionName}:Host is not set");
        _from = _options.From ?? throw new InvalidOperationException($"{SmtpOptions.SectionName}:From is not set");
        _logger = logger;
    }

    public bool IsConfigured => true;

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(_options.FromName, _from));
        mime.To.Add(MailboxAddress.Parse(message.To));
        mime.Subject = message.Subject;
        mime.Body = new TextPart("plain") { Text = message.TextBody };

        // No protocol logger: it would write the message, password included, to the log
        using var client = new SmtpClient();
        client.Timeout = _options.TimeoutSeconds * 1000;
        try
        {
            await client.ConnectAsync(_host, _options.Port, SecureSocketOptionsFor(_options.Security), cancellationToken);
            if (!string.IsNullOrEmpty(_options.Username))
            {
                await client.AuthenticateAsync(_options.Username, _options.Password ?? "", cancellationToken);
            }
            await client.SendAsync(mime, cancellationToken);
            await client.DisconnectAsync(quit: true, cancellationToken);
        }
        catch (SmtpCommandException ex)
        {
            throw Failed($"SMTP {(int)ex.StatusCode}", ex);
        }
        catch (AuthenticationException ex)
        {
            throw Failed("SMTP login refused", ex);
        }
        catch (Exception ex) when (ex is SocketException or IOException or SmtpProtocolException or SslHandshakeException or TimeoutException)
        {
            throw Failed("SMTP connection failed", ex);
        }
    }

    private EmailDeliveryException Failed(string reason, Exception ex)
    {
        // The exception's own text can quote the server's reply, which may echo the recipient
        _logger.LogWarning("Email not sent: {Reason} ({ExceptionType})", reason, ex.GetType().Name);
        return new EmailDeliveryException(reason);
    }

    private static SecureSocketOptions SecureSocketOptionsFor(string security) => security switch
    {
        "StartTls" => SecureSocketOptions.StartTls,
        "SslOnConnect" => SecureSocketOptions.SslOnConnect,
        "None" => SecureSocketOptions.None,
        _ => throw new InvalidOperationException($"{SmtpOptions.SectionName}:Security is not valid")
    };
}
