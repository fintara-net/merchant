using PermissionApp.Domain.Common;

namespace PermissionApp.Domain.Entities;

public sealed class UserRole : BaseEntity
{
    public UserRole(Guid userId, Guid? tenantId, Guid roleId)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("UserId cannot be empty.", nameof(userId));
        }
        UserId = userId;

        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId cannot be an empty guid; use null for a system-wide role assignment.", nameof(tenantId));
        }
        TenantId = tenantId;

        if (roleId == Guid.Empty)
        {
            throw new ArgumentException("RoleId cannot be empty.", nameof(roleId));
        }
        RoleId = roleId;

    }

    public Guid UserId { get; private set; }
    public Guid? TenantId { get; private set; }
    public Guid RoleId { get; private set; }
   
}