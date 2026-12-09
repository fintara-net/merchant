using PermissionApp.Domain.Common;

namespace PermissionApp.Domain.Entities;

/// <summary>
/// A model sold on EMI, e.g. "Apple iPhone 16 (128 GB)". Global products (no owner) are Fintara's
/// and every merchant sells them; a merchant's own products are only for that merchant. Each
/// unit's IMEI or serial number is recorded on the loan, not here.
/// </summary>
public sealed class Product : BaseEntity
{
    private Product() { }

    public Product(
        Guid? ownerMerchantId, Guid categoryId, string sku, string name, string brand, decimal mrp,
        string? model, IEnumerable<string> specs)
    {
        OwnerMerchantId = ownerMerchantId;
        Sku = sku;
        Update(categoryId, name, brand, mrp, model, specs);
        IsActive = true;
    }

    /// <summary>The merchant that owns it; null for a global product.</summary>
    public Guid? OwnerMerchantId { get; private set; }

    public Guid CategoryId { get; private set; }
    public string Sku { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string Brand { get; private set; } = null!;

    /// <summary>In rupees, as the lending system takes it.</summary>
    public decimal Mrp { get; private set; }

    /// <summary>The maker's model number, e.g. "SM-A566E".</summary>
    public string? Model { get; private set; }

    /// <summary>Key specifications, shown on the loan application page.</summary>
    public List<string> Specs { get; private set; } = [];

    /// <summary>Where the photo is kept, e.g. "products/{id}/{random}.webp"; never a full URL.</summary>
    public string? ImageKey { get; private set; }

    /// <summary>
    /// True once the seeder has given this sample product its picture. It never gives it again, so
    /// a picture someone removed or replaced stays that way.
    /// </summary>
    public bool SampleImageApplied { get; private set; }

    /// <summary>Inactive products stay listed but can't be sold.</summary>
    public bool IsActive { get; private set; }

    /// <summary>The phone can be locked if the customer misses EMIs (needs its IMEI).</summary>
    public bool DeviceLockEnabled { get; private set; }

    /// <summary>Set when archived (our delete): hidden everywhere but kept.</summary>
    public DateTime? ArchivedAt { get; private set; }

    public bool IsGlobal => OwnerMerchantId is null;
    public bool IsArchived => ArchivedAt is not null;

    public void Update(Guid categoryId, string name, string brand, decimal mrp, string? model, IEnumerable<string> specs)
    {
        CategoryId = categoryId;
        Name = name;
        Brand = brand;
        Mrp = mrp;
        Model = model;
        Specs = specs.ToList();
    }

    public void SetActive(bool active)
    {
        IsActive = active;
    }

    public void SetDeviceLock(bool enabled)
    {
        DeviceLockEnabled = enabled;
    }

    /// <summary>Replaces or removes the photo; the old file is deleted by the caller.</summary>
    public void SetImage(string? key)
    {
        ImageKey = key;
    }

    /// <summary>The seeded picture of a sample product; only ever once.</summary>
    public void ApplySampleImage(string key)
    {
        ImageKey = key;
        SampleImageApplied = true;
    }

    /// <summary>Someone chose this sample product's picture before the seeder did: it never seeds one.</summary>
    public void SkipSampleImage()
    {
        SampleImageApplied = true;
    }

    /// <summary>Its brand was renamed in the brand list.</summary>
    public void RenameBrand(string brand)
    {
        Brand = brand;
    }

    /// <summary>An archived product can never be sold again.</summary>
    public void Archive()
    {
        ArchivedAt ??= DateTime.UtcNow;
        IsActive = false;
    }
}
