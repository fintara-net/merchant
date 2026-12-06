namespace PermissionApp.Application.Common.Storage;

/// <summary>
/// Where uploaded files live: the server's disk now, object storage (S3) later. Callers only
/// ever see keys like "products/{id}/{name}.webp"; the database keeps the key, never a URL, so
/// moving storage means copying the files with the same keys and changing the settings.
/// </summary>
public interface IFileStorage
{
    Task SaveAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default);

    /// <summary>Removes the file; a missing file is not an error.</summary>
    Task DeleteAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Opens the file for reading, or null when it isn't there.</summary>
    Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>The address a browser loads the file from, built from the settings at read time.</summary>
    string PublicUrl(string key);
}
