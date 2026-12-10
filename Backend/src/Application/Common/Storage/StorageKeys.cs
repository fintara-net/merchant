namespace PermissionApp.Application.Common.Storage;

/// <summary>Storage keys. A new random name on every upload, so browsers never show an old copy.</summary>
public static class StorageKeys
{
    public static string ProductImage(Guid productId, string extension) =>
        $"products/{productId:N}/{Guid.NewGuid():N}.{extension}";

    /// <summary>The folder served publicly at /files (product photos only)</summary>
    public const string PublicFolder = "products";

    /// <summary>A loan's settlement document; outside the public folder, so never served without sign-in</summary>
    public static string LoanDocument(Guid applicationId, string kind, string extension) =>
        $"loan-documents/{applicationId:N}/{kind}-{Guid.NewGuid():N}.{extension}";

    /// <summary>A merchant's company paper or cheque copy; private, read only through the API</summary>
    public static string MerchantDocument(Guid merchantId, string extension) =>
        $"merchant-documents/{merchantId:N}/{Guid.NewGuid():N}.{extension}";
}
