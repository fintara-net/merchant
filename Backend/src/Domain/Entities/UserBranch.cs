using PermissionApp.Domain.Common;

namespace PermissionApp.Domain.Entities;

public sealed class UserBranch : BaseEntity
{
    public UserBranch(Guid userId, Guid tenantId,Guid branchId, bool isActive)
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

        if (branchId == Guid.Empty)
        {
            throw new ArgumentException("BranchId cannot be empty.", nameof(branchId));
        }
        BranchId = branchId;

        IsActive = isActive;
    }
    public Guid UserId { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid BranchId { get; private set; }
    public bool IsActive { get; private set; }
    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;
}