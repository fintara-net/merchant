namespace PermissionApp.Application.Common.Storage;

/// <summary>Storage keys. A new random name on every upload, so browsers never show an old copy.</summary>
public static class StorageKeys
{
    public static string ProductImage(Guid productId, string extension) =>
        $"products/{productId:N}/{Guid.NewGuid():N}.{extension}";
}
