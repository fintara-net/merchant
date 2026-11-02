using PermissionApp.Domain.Common;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Domain.Entities;

public sealed class User: BaseEntity
{
    public User(string username, string email, string passwordHash, string firstName, string lastName, string? phoneNumber)
    {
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
    public string Username { get; private set; } = null!;
    public string Email { get; private set; } = null!;
    public string PasswordHash { get; private set; } = null!;
    public string FirstName { get; private set; } = null!;
    public string LastName { get; private set; } = null!;
    public string? PhoneNumber { get; private set; }
    public int FailedLoginAttempts { get; private set; }
    /// <summary>Set after too many wrong passwords; the account unlocks by itself once this time passes.</summary>
    public DateTime? LockedUntil { get; private set; }
    public DateTime? LastLoginAt { get; private set; }
    public UserStatus Status { get; private set; }

    public void UpdateDetails(string email, string firstName, string lastName, string? phoneNumber)
    {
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
