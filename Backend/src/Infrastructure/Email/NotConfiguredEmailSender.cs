using PermissionApp.Application.Common.Email;

namespace PermissionApp.Infrastructure.Email;

/// <summary>Used when the server has no email settings: says so instead of sending.</summary>
public sealed class NotConfiguredEmailSender : IEmailSender
{
    public const string Reason = "Email isn't set up on this server";

    public bool IsConfigured => false;

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default) =>
        throw new EmailDeliveryException(Reason);
}
