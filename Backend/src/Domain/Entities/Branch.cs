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

    /// <summary>
    /// Set for an outlet: the branch it belongs to. Null for a branch, which belongs to the
    /// merchant directly (merchant → branch → outlet).
    /// </summary>
    public Guid? ParentBranchId { get; private set; }

    public string? ContactNumber { get; private set; }

    /// <summary>Order among its siblings, as entered during onboarding.</summary>
    public int Position { get; private set; }

    /// <summary>A branch (no parent) or an outlet (with its branch), added during onboarding.</summary>
    public static Branch CreateForOnboarding(Guid tenantId, Guid? parentBranchId, int position, string name, string contactNumber) =>
        new(tenantId, name, "BR-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant())
        {
            ParentBranchId = parentBranchId,
            Position = position,
            ContactNumber = contactNumber
        };

    public void UpdateOnboardingDetails(int position, string name, string contactNumber)
    {
        UpdateDetails(name, Code);
        Position = position;
        ContactNumber = contactNumber;
    }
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