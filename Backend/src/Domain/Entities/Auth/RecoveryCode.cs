namespace PermissionApp.Domain.Entities;

/// <summary>
/// A one-time code that signs the user in when they don't have their authenticator app.
/// Only a hash is stored; the user sees the code once, when it is made.
/// </summary>
public sealed class RecoveryCode
{
    // For EF Core
    private RecoveryCode() { }

    public RecoveryCode(Guid userId, string codeHash, DateTime createdAt)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User ID cannot be empty.", nameof(userId));
        }
        if (string.IsNullOrWhiteSpace(codeHash))
        {
            throw new ArgumentException("Code hash cannot be empty.", nameof(codeHash));
        }
        Id = Guid.NewGuid();
        UserId = userId;
        CodeHash = codeHash;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string CodeHash { get; private set; } = null!;
    public DateTime CreatedAt { get; private set; }
    public DateTime? UsedAt { get; private set; }

    public bool IsUsed => UsedAt is not null;

    public void MarkUsed(DateTime utcNow)
    {
        if (IsUsed)
        {
            throw new InvalidOperationException("Recovery code has already been used.");
        }
        UsedAt = utcNow;
    }
}
