using MimeKit;

namespace PermissionApp.Infrastructure.Email;

/// <summary>
/// Settings section "Email:Smtp". Host and From turn email on. Keep the password out of the repository:
/// user-secrets in development, environment variables (Email__Smtp__Password) on servers.
/// </summary>
public sealed class SmtpOptions
{
    public const string SectionName = "Email:Smtp";

    /// <summary>The ways to secure the connection that are allowed</summary>
    public static readonly string[] SecurityModes = ["StartTls", "SslOnConnect", "None"];

    public string? Host { get; set; }
    public int Port { get; set; } = 587;

    /// <summary>Leave empty for a server that needs no login</summary>
    public string? Username { get; set; }
    public string? Password { get; set; }

    /// <summary>The sender address, e.g. no-reply@onebnpl.shop</summary>
    public string? From { get; set; }
    public string FromName { get; set; } = "OneBNPL Plus";

    /// <summary>
    /// StartTls (port 587) or SslOnConnect (465) require encryption. None is for a local test
    /// server only. "Use TLS when offered" isn't allowed: it would send the login in the clear
    /// to a server that doesn't offer it.
    /// </summary>
    public string Security { get; set; } = "StartTls";

    public int TimeoutSeconds { get; set; } = 15;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(From);

    /// <summary>Problems with the settings, empty when they are fine (or email is off)</summary>
    public IEnumerable<string> Problems()
    {
        if (!IsConfigured) yield break;
        if (!SecurityModes.Contains(Security, StringComparer.Ordinal))
            yield return $"{SectionName}:Security must be one of {string.Join(", ", SecurityModes)}";
        if (Port is < 1 or > 65535)
            yield return $"{SectionName}:Port must be between 1 and 65535";
        if (!MailboxAddress.TryParse(From, out var from) || string.IsNullOrEmpty(from.Address) || !from.Address.Contains('@'))
            yield return $"{SectionName}:From must be an email address";
        if (TimeoutSeconds is < 1 or > 300)
            yield return $"{SectionName}:TimeoutSeconds must be between 1 and 300";
    }
}
