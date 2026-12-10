namespace PermissionApp.Domain.Enums;

/// <summary>Whether a user's temporary password was emailed to them, and how that went.</summary>
public enum CredentialDelivery
{
    /// <summary>Shown to the admin who made it, as before; nothing was emailed</summary>
    NotEmailed = 0,

    /// <summary>An email is queued or being retried</summary>
    Pending = 1,

    /// <summary>The mail server accepted the email</summary>
    Delivered = 2,

    /// <summary>Every attempt failed: the user has no working password until Resend</summary>
    NotDelivered = 3
}
