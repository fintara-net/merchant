using PermissionApp.Domain.Common;

namespace PermissionApp.Domain.Entities;

/// <summary>
/// A reward a bank may issue: an engine product code (a payout product or a voucher pool head)
/// with the name the dashboard shows. The engine still decides how it is fulfilled.
/// </summary>
public sealed class RewardProduct : BaseEntity
{
    public const int MaxCodeLength = 64;
    public const int MaxNameLength = 100;

    // For EF Core
    private RewardProduct() { }

    public RewardProduct(Guid tenantId, string code, string name, bool requiresMobileNumber)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        }

        TenantId = tenantId;
        Code = Required(code, MaxCodeLength, nameof(code));
        Update(name, requiresMobileNumber, isActive: true);
    }

    public Guid TenantId { get; private set; }

    /// <summary>The engine's product_code. Fixed once created.</summary>
    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    /// <summary>True for payout products (e.g. a Khalti top-up): the customer's mobile number is needed.</summary>
    public bool RequiresMobileNumber { get; private set; }

    public bool IsActive { get; private set; }

    public void Update(string name, bool requiresMobileNumber, bool isActive)
    {
        Name = Required(name, MaxNameLength, nameof(name));
        RequiresMobileNumber = requiresMobileNumber;
        IsActive = isActive;
    }

    private static string Required(string value, int max, string param)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > max)
        {
            throw new ArgumentException($"{param} is required (at most {max} characters).", param);
        }

        return value.Trim();
    }
}
