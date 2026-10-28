using PermissionApp.Domain.Enums;
using PermissionApp.Domain.Common;

namespace PermissionApp.Domain.Entities;

public sealed class Branch: BaseEntity
{
    public Branch(Guid tenantId, string name, string code)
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
        Status = BranchStatus.Active;
    }
    
    
    public Guid TenantId { get;private set; }
    public string Name { get; private set; } = null!;
    public string Code { get; private set; } = null!;
    public BranchStatus Status { get; private set; }

    public void UpdateDetails(string name, string code)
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
    }

    public void Suspend() => ChangeStatus(BranchStatus.Suspended);
    public void Activate() => ChangeStatus(BranchStatus.Active);
    public void Deactivate() => ChangeStatus(BranchStatus.Deactivated);

    private void ChangeStatus(BranchStatus newStatus)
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