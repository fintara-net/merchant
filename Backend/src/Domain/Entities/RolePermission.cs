using PermissionApp.Domain.Common;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Domain.Entities;

public sealed class RolePermission : BaseEntity
{
    public RolePermission(Guid roleId, Guid permissionId, PermissionAction allowedActions)
    {
        if (roleId == Guid.Empty)
        {
            throw new ArgumentException("RoleId cannot be empty.", nameof(roleId));
        }
        RoleId = roleId;

        if (permissionId == Guid.Empty)
        {
            throw new ArgumentException("PermissionId cannot be empty.", nameof(permissionId));
        }
        PermissionId = permissionId;

        AllowedActions = allowedActions;
    }

    public Guid RoleId { get; private set; }
    public Guid PermissionId { get; private set; }
    public PermissionAction AllowedActions { get; private set; }

    public void Grant(PermissionAction actions) => AllowedActions |= actions;
    public void Revoke(PermissionAction actions) => AllowedActions &= ~actions;
}

