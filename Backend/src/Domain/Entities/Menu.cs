using PermissionApp.Domain.Common;

namespace PermissionApp.Domain.Entities;

public sealed class Menu : BaseEntity
{
    public Menu(Guid? parentId, string name, string? route, string? icon, int sortOrder, string? resourceCode, bool isActive)
    {
        ParentId = parentId;

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Name cannot be null or empty.", nameof(name));
        }
        Name = name;

        Route = route;
        Icon = icon;
        SortOrder = sortOrder;
        ResourceCode = resourceCode;
        IsActive = isActive;
    }

    public Guid? ParentId { get; private set; }
    public string Name { get; private set; } = null!;
    public string? Route { get; private set; }
    public string? Icon { get; private set; }
    public int SortOrder { get; private set; }
    public string? ResourceCode { get; private set; }
    public bool IsActive { get; private set; }
}
