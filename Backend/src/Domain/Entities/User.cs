using PermissionApp.Domain.Common;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Domain.Entities;

public sealed class User: BaseEntity
{
    // For EF Core
    private User() { }

    public User(
        string username,
        string email,
        string passwordHash,
        string firstName,
        string lastName,
        string? phoneNumber,
        UserType type,
        Guid? organisationId,
        string? middleName = null)
    {
        // A super admin belongs to no organisation; bank and merchant users belong to exactly one.
        if (type == UserType.SuperAdmin && organisationId is not null)
        {
            throw new ArgumentException("A super admin cannot belong to an organisation.", nameof(organisationId));
        }
        if (type != UserType.SuperAdmin && (organisationId is null || organisationId == Guid.Empty))
        {
            throw new ArgumentException("Bank and merchant users must belong to an organisation.", nameof(organisationId));
        }
        Type = type;
        OrganisationId = organisationId;
        MiddleName = string.IsNullOrWhiteSpace(middleName) ? null : middleName;

        if(string.IsNullOrWhiteSpace(username))
        {
            throw new ArgumentException("Username cannot be null or empty.", nameof(username));
        }
        Username = username;

        if(string.IsNullOrWhiteSpace(email))
        {
            throw new ArgumentException("Email cannot be null or empty.", nameof(email));
        }
        Email = email;

        if(string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new ArgumentException("Password hash cannot be null or empty.", nameof(passwordHash));
        }
        PasswordHash = passwordHash;

        if(string.IsNullOrWhiteSpace(firstName))
        {
            throw new ArgumentException("First name cannot be null or empty.", nameof(firstName));
        }
        FirstName = firstName;

        if(string.IsNullOrWhiteSpace(lastName))
        {
            throw new ArgumentException("Last name cannot be null or empty.", nameof(lastName));
        }
        LastName = lastName;

        PhoneNumber = phoneNumber;
        Status = UserStatus.Active;
    }
    /// <summary>Fixed at creation: decides whose data the user sees.</summary>
    public UserType Type { get; private set; }

    /// <summary>The bank or merchant (tenant) the user belongs to; null for the super admin. Fixed at creation.</summary>
    public Guid? OrganisationId { get; private set; }

    public string Username { get; private set; } = null!;
    public string Email { get; private set; } = null!;
    public string PasswordHash { get; private set; } = null!;
    public string FirstName { get; private set; } = null!;
    public string LastName { get; private set; } = null!;
    public string? MiddleName { get; private set; }
    public string? PhoneNumber { get; private set; }
    public int FailedLoginAttempts { get; private set; }
    /// <summary>Set after too many wrong passwords; the account unlocks by itself once this time passes.</summary>
    public DateTime? LockedUntil { get; private set; }
    public DateTime? LastLoginAt { get; private set; }
    public UserStatus Status { get; private set; }

    public void UpdateDetails(string username, string email, string firstName, string? middleName, string lastName, string? phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            throw new ArgumentException("Username cannot be null or empty.", nameof(username));
        }
        Username = username;
        MiddleName = string.IsNullOrWhiteSpace(middleName) ? null : middleName;

        if (string.IsNullOrWhiteSpace(email))
        {
            throw new ArgumentException("Email cannot be null or empty.", nameof(email));
        }
        Email = email;

        if (string.IsNullOrWhiteSpace(firstName))
        {
            throw new ArgumentException("First name cannot be null or empty.", nameof(firstName));
        }
        FirstName = firstName;

        if (string.IsNullOrWhiteSpace(lastName))
        {
            throw new ArgumentException("Last name cannot be null or empty.", nameof(lastName));
        }
        LastName = lastName;

        PhoneNumber = phoneNumber;
    }

    /// <summary>The dashboard only knows active and inactive.</summary>
    public void SetActive(bool active) => ChangeStatus(active ? UserStatus.Active : UserStatus.Deactivated);

    private static readonly DateTime IndefiniteLockEnd = new(9999, 12, 31, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Locked by an admin, as opposed to a timed lockout after wrong passwords.</summary>
    public bool IsLockedByAdmin => LockedUntil == IndefiniteLockEnd;

    /// <summary>Locks the account until an admin unlocks it (no automatic end).</summary>
    public void LockIndefinitely()
    {
        LockedUntil = IndefiniteLockEnd;
        FailedLoginAttempts = 0;
    }

    public void Suspend() => ChangeStatus(UserStatus.Suspended);
    public void Activate() => ChangeStatus(UserStatus.Active);
    public void Deactivate() => ChangeStatus(UserStatus.Deactivated);

    private void ChangeStatus(UserStatus newStatus)
    {
        // Idempotent on purpose: calling Activate()/Suspend()/Deactivate() when already in
        // that state is a no-op, not an error - a retried request after a network blip
        // shouldn't fail just because the first attempt actually succeeded.
        if (Status == newStatus)
        {
            return;
        }
        Status = newStatus;
    }

    public void SetPasswordHash(string newPasswordHash)
    {
        if (string.IsNullOrWhiteSpace(newPasswordHash))
        {
            throw new ArgumentException("Password hash cannot be null or empty.", nameof(newPasswordHash));
        }
        PasswordHash = newPasswordHash;
    }

    /// <summary>
    /// True after an admin set a temporary password (new login or reset). The user can only
    /// change their password until they replace it with their own.
    /// </summary>
    public bool MustChangePassword { get; private set; }

    /// <summary>A password made by an admin: the user must replace it at the next sign-in.</summary>
    public void SetTemporaryPassword(string passwordHash)
    {
        SetPasswordHash(passwordHash);
        MustChangePassword = true;
    }

    /// <summary>Whether this user's temporary password was emailed, and how that went</summary>
    public CredentialDelivery CredentialDelivery { get; private set; }

    /// <summary>A credentials email is queued: the worker sets the password when it sends</summary>
    public void AwaitCredentialEmail() => CredentialDelivery = CredentialDelivery.Pending;

    /// <summary>The mail server accepted the credentials email</summary>
    public void CredentialsDelivered()
    {
        if (CredentialDelivery == CredentialDelivery.Pending) CredentialDelivery = CredentialDelivery.Delivered;
    }

    /// <summary>Every attempt to email the credentials failed</summary>
    public void CredentialsNotDelivered()
    {
        if (CredentialDelivery == CredentialDelivery.Pending) CredentialDelivery = CredentialDelivery.NotDelivered;
    }

    /// <summary>A password the user chose themselves.</summary>
    public void ChangePassword(string passwordHash)
    {
        SetPasswordHash(passwordHash);
        MustChangePassword = false;
    }

    /// <summary>The authenticator app secret, encrypted. Set once the user has confirmed a code.</summary>
    public string? TwoFactorSecret { get; private set; }

    /// <summary>A secret shown during setup that the user hasn't confirmed with a code yet.</summary>
    public string? TwoFactorPendingSecret { get; private set; }

    public DateTime? TwoFactorEnabledAt { get; private set; }

    /// <summary>The 30-second window of the last code accepted. Older or equal windows are refused, so a code works once.</summary>
    public long? TwoFactorLastUsedStep { get; private set; }

    public bool TwoFactorEnabled => TwoFactorEnabledAt is not null && TwoFactorSecret is not null;

    /// <summary>Starts setup with a new secret. Any earlier unconfirmed secret is replaced.</summary>
    public void BeginTwoFactorSetup(string protectedSecret)
    {
        if (TwoFactorEnabled)
        {
            throw new InvalidOperationException("Two-factor authentication is already on.");
        }
        if (string.IsNullOrWhiteSpace(protectedSecret))
        {
            throw new ArgumentException("Secret cannot be empty.", nameof(protectedSecret));
        }
        TwoFactorPendingSecret = protectedSecret;
    }

    /// <summary>The user typed a correct code for the pending secret: it becomes their secret.</summary>
    public void EnableTwoFactor(DateTime utcNow, long usedStep)
    {
        if (TwoFactorPendingSecret is null)
        {
            throw new InvalidOperationException("Two-factor setup hasn't been started.");
        }
        TwoFactorSecret = TwoFactorPendingSecret;
        TwoFactorPendingSecret = null;
        TwoFactorEnabledAt = utcNow;
        TwoFactorLastUsedStep = usedStep;
    }

    /// <summary>
    /// Accepts a code's time window only if it is newer than the last one used.
    /// Returns false for a code that was already used.
    /// </summary>
    public bool TryUseTwoFactorStep(long step)
    {
        if (TwoFactorLastUsedStep is not null && step <= TwoFactorLastUsedStep)
        {
            return false;
        }
        TwoFactorLastUsedStep = step;
        return true;
    }

    /// <summary>Removes the authenticator. The user has to set it up again at the next sign-in.</summary>
    public void ResetTwoFactor()
    {
        TwoFactorSecret = null;
        TwoFactorPendingSecret = null;
        TwoFactorEnabledAt = null;
        TwoFactorLastUsedStep = null;
    }

    public const int MaxFailedLoginAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public bool IsLockedAt(DateTime utcNow) => LockedUntil is not null && LockedUntil > utcNow;

    public void RecordFailedLogin(DateTime utcNow)
    {
        // A lock that has run out starts a fresh count instead of carrying old failures over.
        if (LockedUntil is not null && LockedUntil <= utcNow)
        {
            LockedUntil = null;
            FailedLoginAttempts = 0;
        }

        FailedLoginAttempts++;
        if (FailedLoginAttempts >= MaxFailedLoginAttempts)
        {
            LockedUntil = utcNow.Add(LockoutDuration);
            FailedLoginAttempts = 0;
        }
    }

    /// <summary>A right 2FA code after some wrong ones: the count towards a lockout starts again.</summary>
    public void ResetFailedAttempts() => FailedLoginAttempts = 0;

    public void RecordSuccessfulLogin(DateTime utcNow)
    {
        FailedLoginAttempts = 0;
        LockedUntil = null;
        LastLoginAt = utcNow;
    }

    public void Unlock(DateTime utcNow)
    {
        if (!IsLockedAt(utcNow))
        {
            throw new InvalidOperationException("User is not locked.");
        }
        LockedUntil = null;
        FailedLoginAttempts = 0;
    }
}
