using PermissionApp.Domain.Common;
namespace PermissionApp.Domain.Entities;

public sealed class UserTenant : BaseEntity
{
    public UserTenant(Guid userId, Guid tenantId, bool isDefault, bool isActive)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("UserId cannot be empty.", nameof(userId));
        }
        UserId = userId;

        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        }
        TenantId = tenantId;
        
        IsDefault = isDefault;
        IsActive = isActive;
    }
    public Guid UserId { get; private set; }
    public Guid TenantId { get; private set; }
    public bool IsDefault { get; private set; }
    public bool IsActive { get; private set; }

    public void MakeDefault() => IsDefault = true;
    public void ClearDefault() => IsDefault = false;
    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;
}