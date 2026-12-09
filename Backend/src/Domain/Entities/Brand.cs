using PermissionApp.Domain.Common;

namespace PermissionApp.Domain.Entities;

/// <summary>
/// A product brand, e.g. "Samsung". Global and managed by Fintara, like categories. Products keep
/// the brand's name (loans copy it); the slug is set once and never changes.
/// </summary>
public sealed class Brand : BaseEntity
{
    private Brand() { }

    public Brand(string slug, string name)
    {
        Slug = slug;
        Name = name;
    }

    public string Slug { get; private set; } = null!;
    public string Name { get; private set; } = null!;

    /// <summary>Set when archived (our delete): hidden everywhere but kept.</summary>
    public DateTime? ArchivedAt { get; private set; }

    public void Rename(string name)
    {
        Name = name;
    }

    public void Archive()
    {
        ArchivedAt ??= DateTime.UtcNow;
    }
}
