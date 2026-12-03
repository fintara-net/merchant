using PermissionApp.Domain.Common;

namespace PermissionApp.Domain.Entities;

/// <summary>
/// A group of products, e.g. "Mobile phones". Global and managed by Fintara. The slug is set
/// once and never changes, because products and links point to it.
/// </summary>
public sealed class ProductCategory : BaseEntity
{
    private ProductCategory() { }

    public ProductCategory(string slug, string name, bool needsImei)
    {
        Slug = slug;
        Name = name;
        NeedsImei = needsImei;
    }

    public string Slug { get; private set; } = null!;
    public string Name { get; private set; } = null!;

    /// <summary>Units are identified by IMEI (phones); otherwise by serial number.</summary>
    public bool NeedsImei { get; private set; }

    /// <summary>Set when archived (our delete): hidden everywhere but kept.</summary>
    public DateTime? ArchivedAt { get; private set; }

    public bool IsArchived => ArchivedAt is not null;

    public void Update(string name, bool needsImei)
    {
        Name = name;
        NeedsImei = needsImei;
    }

    public void Archive()
    {
        ArchivedAt ??= DateTime.UtcNow;
    }
}
