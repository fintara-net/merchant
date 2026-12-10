namespace PermissionApp.Application.Common.Email;

/// <summary>A plain-text email to one recipient.</summary>
public sealed record EmailMessage(string To, string Subject, string TextBody);

/// <summary>Sends email. Knows nothing about what the email is for.</summary>
public interface IEmailSender
{
    /// <summary>False when the server has no email settings: nothing can be sent</summary>
    bool IsConfigured { get; }

    /// <summary>Throws <see cref="EmailDeliveryException"/> when the email couldn't be handed over.</summary>
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}

/// <summary>
/// The email wasn't sent. <see cref="Exception.Message"/> is only a short reason such as
/// "SMTP 421", never the message, its recipient or a server's own words, so it's safe to store and log.
/// </summary>
public sealed class EmailDeliveryException(string reason, Exception? inner = null) : Exception(reason, inner);
