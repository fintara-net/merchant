namespace PermissionApp.Domain.Entities;

public sealed class RefreshToken
{
    public Guid Id { get;private set; }

    public Guid UserId { get; private set; }
    public Guid? TenantId { get; private set; }

    public string TokenHash { get; private set; } = null!;
    public DateTime ExpiresAt { get; private set; }
    public DateTime? RevokedAt { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public RefreshToken(Guid userId, string tokenHash, DateTime expiresAt, Guid? tenantId = null)
    {
        Id = Guid.NewGuid();

        if(userId == Guid.Empty)
        {
            throw new ArgumentException("User ID cannot be empty.", nameof(userId));
        }
        UserId = userId;
        TenantId = tenantId;

        if(string.IsNullOrWhiteSpace(tokenHash))
        {
            throw new ArgumentException("Token hash cannot be null or empty.", nameof(tokenHash));
        }
        TokenHash = tokenHash;

        if(expiresAt <= DateTime.UtcNow)
        {
            throw new ArgumentException("Expiration date must be in the future.", nameof(expiresAt));
        }
        ExpiresAt = expiresAt;

        CreatedAt = DateTime.UtcNow;
    }

    public void Revoke()
    {
        if (RevokedAt != null)
        {
            throw new InvalidOperationException("Token has already been revoked.");
        }

        RevokedAt = DateTime.UtcNow;
    }

    public bool IsExpired => DateTime.UtcNow >= ExpiresAt;
    public bool IsRevoked => RevokedAt != null;
    public bool IsActive => !IsExpired && !IsRevoked;
}