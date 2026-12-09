using PermissionApp.Domain.Common;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Domain.Entities;

public sealed class Role: BaseEntity
{
    public Role(Guid? tenantId, string name, string code, string? description, bool isSystemRole, bool isActive)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        }
        TenantId = tenantId;

        if(string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Name cannot be null or empty.", nameof(name));
        }
        Name = name;

        if(string.IsNullOrWhiteSpace(code))
        {
            throw new ArgumentException("Code cannot be null or empty.", nameof(code));
        }
        Code = code;

        Description = description;

        if(isSystemRole && tenantId.HasValue)
        {
            throw new ArgumentException("System roles cannot be associated with a tenant.", nameof(tenantId));
        }
        if(!isSystemRole && !tenantId.HasValue)
        {
            throw new ArgumentException("Non-system roles must be associated with a tenant.", nameof(tenantId));
        }
        IsSystemRole = isSystemRole;

        
        IsActive = isActive;
    }
    
    public Guid? TenantId { get; private set; }
    public string Name { get; private set; } = null!;
    public string Code { get; private set; } = null!;
    public string? Description { get; private set; }
    public bool IsSystemRole { get; private set; }
    public bool IsActive { get; private set; }

    /// <summary>
    /// Unused: left from an earlier design where the role decided how much of a merchant its users
    /// see. Where a user works (UserBranches) decides that now. Kept because columns are never
    /// dropped; PlaceScopingRuleTests stops it being read.
    /// </summary>
    public RoleLevel Level { get; private set; } = RoleLevel.Merchant;

    public void UpdateDetails(string name, string? description)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Name cannot be null or empty.", nameof(name));
        }
        Name = name;

        Description = description;
    }

    public void Activate() => ChangeStatus(true);
    public void Deactivate() => ChangeStatus(false);

    private void ChangeStatus(bool newStatus)
    {
        // Idempotent on purpose: calling Activate()/Deactivate() when already in that state
        // is a no-op, not an error - a retried request after a network blip shouldn't fail
        // just because the first attempt actually succeeded.
        if (IsActive == newStatus)
        {
            return;
        }
        IsActive = newStatus;
    }
}