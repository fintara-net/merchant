using Microsoft.Extensions.Options;
using PermissionApp.Application.Common.Email;

namespace PermissionApp.Application.Features.Users.Credentials;

/// <summary>Settings section "Email": what the credentials email links to.</summary>
public sealed class CredentialsEmailSettings
{
    public const string SectionName = "Email";

    /// <summary>The dashboard's sign-in page, e.g. https://lending.onebnpl.shop/login</summary>
    public string? LoginUrl { get; set; }

    public bool HasLoginUrl =>
        Uri.TryCreate(LoginUrl, UriKind.Absolute, out var url) && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp);
}

/// <summary>Whether "Email credentials to user" can be used: email is set up and the sign-in page is known.</summary>
public sealed class CredentialsEmailAvailability(IEmailSender sender, IOptions<CredentialsEmailSettings> settings)
{
    public bool IsAvailable => sender.IsConfigured && settings.Value.HasLoginUrl;
}

/// <summary>The email with a new user's sign-in details. Plain text: no tracking, no images.</summary>
public static class CredentialsEmail
{
    public const string Subject = "Your OneBNPL Plus sign-in";

    public static EmailMessage Build(string to, string username, string temporaryPassword, string loginUrl) => new(
        to,
        Subject,
        $"""
        Hello,

        An account has been created for you on OneBNPL Plus.

        Sign in at: {loginUrl}
        Username: {username}
        Temporary password: {temporaryPassword}

        You will be asked to choose a new password the first time you sign in.
        If you received more than one of these emails, use the newest one: earlier passwords no longer work.

        If you weren't expecting this, you can ignore this email.
        """);
}
