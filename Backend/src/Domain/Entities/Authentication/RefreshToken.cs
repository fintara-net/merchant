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

    /// <summary>
    /// The sign-in this token belongs to: the first token's id, kept by every token it is
    /// refreshed into. Browser tabs of one sign-in share it.
    /// </summary>
    public Guid FamilyId { get; private set; }

    /// <summary>
    /// When the user last proved 2FA in this sign-in (the code at sign-in, setting it up, or a
    /// check before a change). Changes are allowed for a few minutes after it.
    /// </summary>
    public DateTime? TwoFactorVerifiedAt { get; private set; }

    /// <summary>For EF Core when loading</summary>
    private RefreshToken() { }

    /// <param name="familyId">The sign-in it continues (when refreshing); a new sign-in when null.</param>
    public RefreshToken(Guid userId, string tokenHash, DateTime expiresAt, Guid? tenantId = null, Guid? familyId = null)
    {
        Id = Guid.NewGuid();
        FamilyId = familyId ?? Id;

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

    /// <summary>The user proved 2FA at this time (or carries over the time from the token it replaces).</summary>
    public void MarkTwoFactorVerified(DateTime? utcAt) => TwoFactorVerifiedAt = utcAt;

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