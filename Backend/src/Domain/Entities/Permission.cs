using PermissionApp.Domain.Common;

namespace PermissionApp.Domain.Entities;

public sealed class Permission: BaseEntity
{
    public Permission(string code, string name, string module, string? description, bool isSystemPermission, bool isActive)
    {
        if(string.IsNullOrWhiteSpace(code))
        {
            throw new ArgumentException("Code cannot be null or empty.", nameof(code));
        }
        Code = code;

        if(string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Name cannot be null or empty.", nameof(name));
        }
        Name = name;

        if(string.IsNullOrWhiteSpace(module))
        {
            throw new ArgumentException("Module cannot be null or empty.", nameof(module));
        }
        Module = module;

        Description = description;

        IsSystemPermission = isSystemPermission;


        IsActive = isActive;
    }

    // Code is the resource identifier itself (e.g. "branch"), not a resource+action pair -
    // the action is now a bitmask living on RolePermission.AllowedActions, not here.
    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string Module { get; private set; } = null!;
    public string? Description { get; private set; }
    public bool IsSystemPermission { get; private set; }
    public bool IsActive { get; private set; }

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