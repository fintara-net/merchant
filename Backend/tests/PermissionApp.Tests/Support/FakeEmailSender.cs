using PermissionApp.Application.Common.Email;

namespace PermissionApp.Tests.Support;

/// <summary>Keeps every email it is asked to send; can be "not set up", or fail a number of times.</summary>
public sealed class FakeEmailSender : IEmailSender
{
    public bool IsConfigured { get; set; } = true;

    /// <summary>Emails handed over successfully</summary>
    public List<EmailMessage> Sent { get; } = [];

    /// <summary>Every email it was asked to send, including the ones that failed</summary>
    public List<EmailMessage> Attempted { get; } = [];

    /// <summary>Fail this many more sends; int.MaxValue to fail for good</summary>
    public int FailNext { get; set; }

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        Attempted.Add(message);
        if (FailNext > 0)
        {
            if (FailNext != int.MaxValue) FailNext--;
            throw new EmailDeliveryException("SMTP 421");
        }
        Sent.Add(message);
        return Task.CompletedTask;
    }
}
