namespace PermissionApp.Infrastructure.Storage;

/// <summary>Settings "Storage". Provider picks where files go; PublicBaseUrl is how browsers reach them.</summary>
public sealed class StorageOptions
{
    public const string Section = "Storage";

    /// <summary>"Local" (the server's disk) or "S3" (not available yet).</summary>
    public string Provider { get; set; } = "Local";

    /// <summary>Put in front of a key to load it, e.g. "/merchant/files" or a CDN address.</summary>
    public string PublicBaseUrl { get; set; } = "/files";

    public LocalStorageOptions Local { get; set; } = new();
}

public sealed class LocalStorageOptions
{
    /// <summary>The folder files are kept in. In production, an absolute folder outside the app.</summary>
    public string RootPath { get; set; } = "uploads";
}
