using Microsoft.Extensions.Options;
using PermissionApp.Application.Common.Storage;

namespace PermissionApp.Infrastructure.Storage;

/// <summary>
/// Keeps files in a folder on the server. Only the products folder is public (served at /files);
/// loan documents are read through the API, signed in.
/// </summary>
public sealed class LocalFileStorage(IOptions<StorageOptions> options, LocalStorageRoot root) : IFileStorage
{
    public async Task SaveAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        var path = PathOf(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Written beside the target first, then moved in, so nobody ever reads half a file
        var temporary = path + ".uploading";
        try
        {
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await content.CopyToAsync(file, cancellationToken);
            }
            File.Move(temporary, path, overwrite: false);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = PathOf(key);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = PathOf(key);
        return Task.FromResult<Stream?>(File.Exists(path)
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true)
            : null);
    }

    public string PublicUrl(string key) => $"{options.Value.PublicBaseUrl.TrimEnd('/')}/{key}";

    /// <summary>The file's place under the root; a key that tries to leave the root is refused.</summary>
    private string PathOf(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || Path.IsPathRooted(key) || key.Contains('\\'))
        {
            throw new ArgumentException("Not a storage key.", nameof(key));
        }
        var path = Path.GetFullPath(Path.Combine(root.Path, key));
        if (!path.StartsWith(root.Path + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new ArgumentException("Not a storage key.", nameof(key));
        }
        return path;
    }
}

/// <summary>The local storage folder as a full path, worked out once at startup.</summary>
public sealed record LocalStorageRoot(string Path);
