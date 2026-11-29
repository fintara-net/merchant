namespace PermissionApp.Domain.Enums;

/// <summary>Where one reward issuance stands. Stored as text.</summary>
public enum RewardIssuanceStatus
{
    /// <summary>Saved, and the engine request is being sent.</summary>
    Pending = 0,

    /// <summary>The engine confirmed it (STAT0000).</summary>
    Succeeded = 1,

    /// <summary>The engine refused it, or it never reached the engine.</summary>
    Failed = 2,

    /// <summary>
    /// Sent, but no answer came back: the reward may or may not have been issued. Never retried
    /// automatically; someone reconciles it with the engine using the issuance id.
    /// </summary>
    Unknown = 3
}
