using PermissionApp.Domain.Common;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Domain.Entities;
public sealed class Tenant: BaseEntity
{
    public Tenant(string name, string code, string? description)
    {
        if (string.IsNullOrWhiteSpace(name))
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
        Status = TenantStatus.Active;
    }

    public string Name { get; private set; } = null!;
    public string Code { get; private set; } = null!;
    public string? Description { get; private set; }
    public TenantStatus Status { get; private set; }

    public void UpdateDetails(string name, string code, string? description)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Name cannot be null or empty.", nameof(name));
        }
        Name = name;

        if (string.IsNullOrWhiteSpace(code))
        {
            throw new ArgumentException("Code cannot be null or empty.", nameof(code));
        }
        Code = code;

        Description = description;
    }

    public void Suspend() => ChangeStatus(TenantStatus.Suspended);
    public void Activate() => ChangeStatus(TenantStatus.Active);
    public void Deactivate() => ChangeStatus(TenantStatus.Deactivated);

    private void ChangeStatus(TenantStatus newStatus)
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
}